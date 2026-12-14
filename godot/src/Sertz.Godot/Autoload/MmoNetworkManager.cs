using Godot;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace Sertz.Godot.Autoload;

public sealed record RemotePeerState(
    string Id,
    int ShortId,
    string Nickname,
    string Guild,
    string StageId,
    int Level,
    Vector2 Position,
    bool FlipH,
    string SpriteFile);

public sealed record PartyCompanionSpec(
    string Id,
    string Name,
    string Role,
    string Guild,
    string SpriteFile,
    string Greeting);

public sealed record ServerRankEntry(int Rank, string Name, int Level, string Job, int Rebirths);
public sealed record ServerMarketEntry(string ItemName, string Seller, int Price);

/// <summary>
/// CERTZ/SERTZ main 브랜치 MMORPG 백엔드 호환 네트워크 매니저.
/// - main 브랜치 REST API (https://sertz.vercel.app 또는 커스텀 server.js):
///   /api/chat, /api/party, /api/market, /api/rank 실시간 연동
/// - main 브랜치 Socket.IO v4 WebSocket (/socket.io/?EIO=4&transport=websocket):
///   multiplayer/index.js 의 players 스냅샷 & pd 델타 패킷({m:[[n,x,y,flags]], l:[n]}) 호환
/// - 별도 로컬 LAN 멀티플레이(ENetMultiplayerPeer) 및 AI 파티 동료 동행 지원
/// </summary>
public partial class MmoNetworkManager : Node
{
    public const string DefaultApiBase = "https://sertz.vercel.app";
    public const int DefaultPort = 24560;
    public static MmoNetworkManager? Instance { get; private set; }

    public event Action<string, string, Color>? ChatReceived;
    public event Action<RemotePeerState>? RemotePeerUpdated;
    public event Action<string>? RemotePeerLeft;
    public event Action? ConnectionChanged;
    public event Action? PartyChanged;
    public event Action? GuildChanged;

    public string ApiBaseUrl { get; private set; } = DefaultApiBase;
    public string ClientId { get; } = Guid.NewGuid().ToString("N")[..12];
    public int Channel { get; private set; } = 1;
    public string Nickname { get; set; } = "하루";
    public string GuildName { get; private set; } = "라일락 기사단";
    public string ActivePartyCode { get; private set; } = "";
    public string ActivePartySeat { get; private set; } = "";
    public bool SocketConnected => _ws is not null && _ws.GetReadyState() == WebSocketPeer.State.Open && _sioHandshakeDone;
    public bool IsEnetOnline => Multiplayer.MultiplayerPeer is ENetMultiplayerPeer;
    public bool IsOnline => SocketConnected || IsEnetOnline;
    public string StatusText { get; private set; } = "Ch.1 라일락 (main 서버 대기)";

    public Dictionary<string, RemotePeerState> RemotePeers { get; } = [];
    public List<string> ActiveCompanionIds { get; } = [];

    private static readonly System.Net.Http.HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(6) };
    private WebSocketPeer? _ws;
    private bool _sioHandshakeDone;
    private readonly Dictionary<int, string> _shortToId = [];
    private float _wsSendAccum;
    private readonly HashSet<string> _seenChatKeys = [];

    public static readonly PartyCompanionSpec[] AllCompanions =
    [
        new("arin", "수호기사 아린", "탱커", "라일락 기사단", "union_guide.png", "전열은 저에게 맡기세요!"),
        new("yuna", "성녀 유나", "힐러", "별빛 수호대", "lucy.png", "다치지 않게 빛으로 감싸드릴게요."),
        new("seren", "궁수 세렌", "원거리", "자유의 여행자", "fiona.png", "후방 지원 준비 완료!"),
    ];

    public static readonly string[] ChannelNames = ["", "Ch.1 라일락", "Ch.2 칼리야", "Ch.3 별빛"];
    public static readonly string[] GuildOptions = ["라일락 기사단", "별빛 수호대", "자유의 여행자"];

    public override void _EnterTree()
    {
        Instance = this;
    }

    public override void _Ready()
    {
        Multiplayer.PeerConnected += OnEnetPeerConnected;
        Multiplayer.PeerDisconnected += OnEnetPeerDisconnected;
        Multiplayer.ConnectedToServer += OnEnetConnected;
        Multiplayer.ConnectionFailed += OnEnetFailed;
        Multiplayer.ServerDisconnected += OnEnetServerDisconnected;
    }

    public override void _Process(double delta)
    {
        if (_ws is null) return;
        _ws.Poll();
        var state = _ws.GetReadyState();
        if (state == WebSocketPeer.State.Open)
        {
            while (_ws.GetAvailablePacketCount() > 0)
            {
                string raw = _ws.GetPacket().GetStringFromUtf8();
                HandleEngineIoPacket(raw);
            }
        }
        else if (state == WebSocketPeer.State.Closed)
        {
            _ws = null;
            _sioHandshakeDone = false;
            ClearRemotePeers();
            StatusText = $"{ChannelNames[Channel]} (오프라인/REST)";
            ConnectionChanged?.Invoke();
        }
    }

    public void SetServerUrl(string url)
    {
        string clean = (url ?? "").Trim().TrimEnd('/');
        if (string.IsNullOrEmpty(clean)) clean = DefaultApiBase;
        if (!clean.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            && !clean.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            clean = "https://" + clean;
        }
        ApiBaseUrl = clean;
        PushSystemChat($"[서버] API 주소 설정: {ApiBaseUrl}");
        ConnectionChanged?.Invoke();
    }

    /// <summary>main 브랜치 server.js Socket.IO v4 WebSocket 접속 시도.</summary>
    public void ConnectMainSocket(string serverUrl)
    {
        SetServerUrl(serverUrl);
        Disconnect();

        string wsBase = ApiBaseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            ? "wss://" + ApiBaseUrl["https://".Length..]
            : "ws://" + ApiBaseUrl["http://".Length..];
        string wsUrl = $"{wsBase}/socket.io/?EIO=4&transport=websocket";

        _ws = new WebSocketPeer();
        _sioHandshakeDone = false;
        var err = _ws.ConnectToUrl(wsUrl);
        if (err != Error.Ok)
        {
            _ws = null;
            PushSystemChat($"[소켓] 접속 실패 ({err}) — REST API 모드로 계속합니다.");
            return;
        }
        StatusText = $"main 서버 접속 중...";
        PushSystemChat($"[소켓] main 서버({wsBase}) 실시간 동기화 연결 시도...");
        ConnectionChanged?.Invoke();
    }

    private void HandleEngineIoPacket(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return;
        if (raw[0] == '0') // Engine.IO open
        {
            _ws?.SendText("40"); // Socket.IO namespace connect
            return;
        }
        if (raw == "2") // Engine.IO ping
        {
            _ws?.SendText("3"); // pong
            return;
        }
        if (raw.StartsWith("40", StringComparison.Ordinal))
        {
            _sioHandshakeDone = true;
            StatusText = $"main 서버 실시간 연결됨";
            PushChat("월드", "main 멀티플레이 서버(Socket.IO)에 실시간 연결되었습니다!", new Color("86ffb8"));
            SendSocketJoin();
            ConnectionChanged?.Invoke();
            return;
        }
        if (!raw.StartsWith("42", StringComparison.Ordinal)) return;

        try
        {
            using var doc = JsonDocument.Parse(raw[2..]);
            var arr = doc.RootElement;
            if (arr.ValueKind != JsonValueKind.Array || arr.GetArrayLength() < 2) return;
            string ev = arr[0].GetString() ?? "";
            var payload = arr[1];

            if (ev == "players" && payload.ValueKind == JsonValueKind.Array)
            {
                var aliveIds = new HashSet<string>();
                foreach (var item in payload.EnumerateArray())
                {
                    string id = item.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? "" : "";
                    if (string.IsNullOrEmpty(id)) continue;
                    int n = item.TryGetProperty("n", out var nEl) ? nEl.GetInt32() : 0;
                    string name = item.TryGetProperty("name", out var nmEl) ? nmEl.GetString() ?? "모험가" : "모험가";
                    int lv = item.TryGetProperty("lv", out var lvEl) ? lvEl.GetInt32() : 1;
                    float x = item.TryGetProperty("x", out var xEl) ? xEl.GetSingle() : 0f;
                    float y = item.TryGetProperty("y", out var yEl) ? yEl.GetSingle() : 0f;
                    bool flip = item.TryGetProperty("flip", out var fEl) && fEl.GetBoolean();
                    var state = new RemotePeerState(id, n, name, "main 서버", GameState.Instance?.Progression.CurrentStageId ?? "", lv, new Vector2(x, y), flip, "lilac.png");
                    _shortToId[n] = id;
                    RemotePeers[id] = state;
                    aliveIds.Add(id);
                    RemotePeerUpdated?.Invoke(state);
                }
                foreach (string oldId in RemotePeers.Keys.Where(k => !aliveIds.Contains(k)).ToList())
                {
                    RemotePeers.Remove(oldId);
                    RemotePeerLeft?.Invoke(oldId);
                }
            }
            else if (ev == "pd" && payload.ValueKind == JsonValueKind.Object)
            {
                if (payload.TryGetProperty("m", out var moves) && moves.ValueKind == JsonValueKind.Array)
                {
                    foreach (var row in moves.EnumerateArray())
                    {
                        if (row.GetArrayLength() < 4) continue;
                        int n = row[0].GetInt32();
                        if (!_shortToId.TryGetValue(n, out string? id) || !RemotePeers.TryGetValue(id, out var cur)) continue;
                        int flags = row[3].GetInt32();
                        var updated = cur with
                        {
                            Position = new Vector2(row[1].GetSingle(), row[2].GetSingle()),
                            FlipH = (flags & 1) != 0,
                        };
                        RemotePeers[id] = updated;
                        RemotePeerUpdated?.Invoke(updated);
                    }
                }
                if (payload.TryGetProperty("l", out var leftArr) && leftArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in leftArr.EnumerateArray())
                    {
                        int n = el.GetInt32();
                        if (_shortToId.Remove(n, out string? id) && RemotePeers.Remove(id))
                        {
                            RemotePeerLeft?.Invoke(id);
                        }
                    }
                }
            }
            else if (ev == "chat" && payload.ValueKind == JsonValueKind.Object)
            {
                string name = payload.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? "" : "";
                string text = payload.TryGetProperty("text", out var tEl) ? tEl.GetString() ?? "" : "";
                bool sys = payload.TryGetProperty("sys", out var sEl) && sEl.GetBoolean();
                if (!string.IsNullOrEmpty(text))
                {
                    ChatReceived?.Invoke(sys ? "시스템" : "전체", sys ? text : $"[전체] {name}: {text}",
                        sys ? new Color("ffd89c") : new Color("f4f6ff"));
                }
            }
        }
        catch { /* ignore malformed frame */ }
    }

    private void SendSocketJoin()
    {
        if (!SocketConnected) return;
        var gs = GameState.Instance;
        var data = new
        {
            name = Nickname,
            lv = gs?.Progression.Level ?? 1,
            cls = gs?.Progression.ClassKey ?? "warrior",
            stage = gs?.Progression.CurrentStageId ?? "village",
            x = 0,
            y = 0,
            flip = false,
            moving = false,
        };
        _ws?.SendText("42" + JsonSerializer.Serialize(new object[] { "join", data }));
    }

    public void BroadcastPlayerState(string stageId, int level, Vector2 pos, bool flipH, float delta = 0.1f)
    {
        _wsSendAccum += delta;
        if (_wsSendAccum < 0.1f) return;
        _wsSendAccum = 0f;

        if (SocketConnected)
        {
            var data = new
            {
                stage = stageId,
                lv = level,
                cls = GameState.Instance?.Progression.ClassKey ?? "warrior",
                x = Math.Round(pos.X),
                y = Math.Round(pos.Y),
                flip = flipH,
                moving = true,
            };
            _ws?.SendText("42" + JsonSerializer.Serialize(new object[] { "state", data }));
        }
        else if (IsEnetOnline)
        {
            Rpc(nameof(RpcSyncEnetState), Nickname, GuildName, stageId, level, pos, flipH);
        }
    }

    // ------------------------------------------------------------------
    // main 브랜치 REST API 연동 (/api/chat, /api/party, /api/market, /api/rank)
    // ------------------------------------------------------------------
    public async Task PollRestChatAsync()
    {
        try
        {
            string url = string.IsNullOrEmpty(ActivePartyCode)
                ? $"{ApiBaseUrl}/api/chat"
                : $"{ApiBaseUrl}/api/chat?p={ActivePartyCode}";
            using var resp = await Http.GetAsync(url);
            if (!resp.IsSuccessStatusCode) return;
            string body = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("list", out var list) || list.ValueKind != JsonValueKind.Array) return;
            foreach (var item in list.EnumerateArray())
            {
                string name = item.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? "모험가" : "모험가";
                string text = item.TryGetProperty("text", out var tEl) ? tEl.GetString() ?? "" : "";
                long ts = item.TryGetProperty("t", out var tsEl) && tsEl.ValueKind == JsonValueKind.Number ? tsEl.GetInt64() : 0;
                string key = $"{ts}:{name}:{text}";
                if (string.IsNullOrEmpty(text) || !_seenChatKeys.Add(key)) continue;
                string ch = string.IsNullOrEmpty(ActivePartyCode) ? "전체" : "파티";
                Color col = ch == "파티" ? new Color("8fd8ff") : new Color("f4f6ff");
                Callable.From(() => ChatReceived?.Invoke(ch, $"[{ch}] {name}: {text}", col)).CallDeferred();
            }
        }
        catch { /* offline safe */ }
    }

    public async Task SendRestChatAsync(string text)
    {
        try
        {
            var gs = GameState.Instance;
            var payload = new
            {
                name = Nickname,
                text,
                cid = ClientId,
                cls = gs?.Progression.ClassKey ?? "warrior",
                lv = gs?.Progression.Level ?? 1,
                party = string.IsNullOrEmpty(ActivePartyCode) ? null : ActivePartyCode,
            };
            using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            await Http.PostAsync($"{ApiBaseUrl}/api/chat", content);
        }
        catch { /* offline safe */ }
    }

    public async Task<string> CreateOrJoinRestPartyAsync(string action, string code = "")
    {
        try
        {
            var gs = GameState.Instance;
            var payload = new
            {
                action,
                cid = ClientId,
                name = Nickname,
                lv = gs?.Progression.Level ?? 1,
                cls = gs?.Progression.ClassKey ?? "warrior",
                code = code.Trim().ToUpperInvariant(),
                seat = ActivePartySeat,
            };
            using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var resp = await Http.PostAsync($"{ApiBaseUrl}/api/party", content);
            string body = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode) return $"요청 실패 ({(int)resp.StatusCode})";
            using var doc = JsonDocument.Parse(body);
            if (action == "leave")
            {
                ActivePartyCode = "";
                ActivePartySeat = "";
                Callable.From(() =>
                {
                    PushChat("파티", "온라인 파티에서 탈퇴했습니다.", new Color("8fd8ff"));
                    PartyChanged?.Invoke();
                }).CallDeferred();
                return "파티 탈퇴 완료";
            }
            if (doc.RootElement.TryGetProperty("party", out var partyEl) && partyEl.TryGetProperty("code", out var cEl))
            {
                ActivePartyCode = cEl.GetString() ?? "";
            }
            if (doc.RootElement.TryGetProperty("seat", out var sEl))
            {
                ActivePartySeat = sEl.GetString() ?? "";
            }
            Callable.From(() =>
            {
                PushChat("파티", $"main 서버 파티 [{ActivePartyCode}] 연결 완료!", new Color("8fd8ff"));
                PartyChanged?.Invoke();
            }).CallDeferred();
            return $"파티 코드: {ActivePartyCode}";
        }
        catch (Exception ex)
        {
            return $"오프라인 상태 ({ex.GetType().Name})";
        }
    }

    public async Task<List<ServerRankEntry>> FetchServerRankingAsync()
    {
        var result = new List<ServerRankEntry>();
        try
        {
            using var resp = await Http.GetAsync($"{ApiBaseUrl}/api/rank?me={Uri.EscapeDataString(Nickname)}");
            if (!resp.IsSuccessStatusCode) return result;
            string body = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("list", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                int idx = 1;
                foreach (var el in list.EnumerateArray().Take(8))
                {
                    string name = el.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? "모험가" : "모험가";
                    int lv = el.TryGetProperty("lv", out var lEl) ? lEl.GetInt32() : 1;
                    string job = el.TryGetProperty("cls", out var cEl) ? cEl.GetString() ?? "전사" : "전사";
                    int reb = el.TryGetProperty("rebirth", out var rEl) ? rEl.GetInt32() : 0;
                    result.Add(new ServerRankEntry(idx++, name, lv, job, reb));
                }
            }
        }
        catch { /* offline fallback handled by UI */ }
        return result;
    }

    public async Task<List<ServerMarketEntry>> FetchServerMarketAsync()
    {
        var result = new List<ServerMarketEntry>();
        try
        {
            using var resp = await Http.GetAsync($"{ApiBaseUrl}/api/market");
            if (!resp.IsSuccessStatusCode) return result;
            string body = await resp.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("listings", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var el in list.EnumerateArray().Take(6))
                {
                    string name = el.TryGetProperty("itemName", out var iEl) ? iEl.GetString() ?? "장비"
                        : el.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? "장비" : "장비";
                    string seller = el.TryGetProperty("sellerName", out var sEl) ? sEl.GetString() ?? "모험가" : "모험가";
                    int price = el.TryGetProperty("price", out var pEl) ? pEl.GetInt32() : 100;
                    result.Add(new ServerMarketEntry(name, seller, price));
                }
            }
        }
        catch { /* offline fallback handled by UI */ }
        return result;
    }

    // ------------------------------------------------------------------
    // 로컬 ENet LAN 멀티플레이 + 채널/파티/길드/채팅 공통 메서드
    // ------------------------------------------------------------------
    public void SwitchChannel(int channel)
    {
        Channel = Math.Clamp(channel, 1, 3);
        if (!IsOnline) StatusText = $"{ChannelNames[Channel]} (main API)";
        PushSystemChat($"[채널] {ChannelNames[Channel]} 채널로 이동했습니다.");
        ConnectionChanged?.Invoke();
    }

    public void SetGuild(string guild)
    {
        GuildName = guild;
        PushChat("길드", $"<{GuildName}> 길드에 합류했습니다!", new Color("86ffb8"));
        GuildChanged?.Invoke();
    }

    public bool ToggleCompanion(string id)
    {
        if (ActiveCompanionIds.Contains(id))
        {
            ActiveCompanionIds.Remove(id);
            var spec = AllCompanions.FirstOrDefault(c => c.Id == id);
            if (spec is not null) PushChat("파티", $"{spec.Name} 님이 파티에서 떠났습니다.", new Color("8fd8ff"));
            PartyChanged?.Invoke();
            return false;
        }
        if (ActiveCompanionIds.Count >= 3) return false;
        ActiveCompanionIds.Add(id);
        var joined = AllCompanions.FirstOrDefault(c => c.Id == id);
        if (joined is not null)
        {
            PushChat("파티", $"{joined.Name}({joined.Role}) 님이 파티에 합류했습니다! \"{joined.Greeting}\"", new Color("8fd8ff"));
        }
        PartyChanged?.Invoke();
        return true;
    }

    public int GetOnlineDisplayCount() => 1 + RemotePeers.Count + ActiveCompanionIds.Count;

    public Error HostServer(int port = DefaultPort)
    {
        Disconnect();
        var peer = new ENetMultiplayerPeer();
        var err = peer.CreateServer(port, 16);
        if (err != Error.Ok)
        {
            PushSystemChat($"[LAN] 서버 개설 실패 (:{port}): {err}");
            return err;
        }
        Multiplayer.MultiplayerPeer = peer;
        StatusText = $"LAN 호스트 (:{port})";
        PushChat("월드", $"LAN 멀티플레이 방을 열었습니다! (포트 {port})", new Color("ffe478"));
        ConnectionChanged?.Invoke();
        return Error.Ok;
    }

    public Error JoinServer(string address, int port = DefaultPort)
    {
        Disconnect();
        var peer = new ENetMultiplayerPeer();
        var err = peer.CreateClient(string.IsNullOrWhiteSpace(address) ? "127.0.0.1" : address.Trim(), port);
        if (err != Error.Ok)
        {
            PushSystemChat($"[LAN] 접속 실패 ({address}:{port}): {err}");
            return err;
        }
        Multiplayer.MultiplayerPeer = peer;
        StatusText = $"LAN 접속 중 ({address}:{port})...";
        ConnectionChanged?.Invoke();
        return Error.Ok;
    }

    public void Disconnect()
    {
        if (_ws is not null)
        {
            _ws.Close();
            _ws = null;
            _sioHandshakeDone = false;
        }
        if (Multiplayer.MultiplayerPeer is ENetMultiplayerPeer enet)
        {
            enet.Close();
        }
        Multiplayer.MultiplayerPeer = null;
        ClearRemotePeers();
        StatusText = $"{ChannelNames[Channel]} (main API)";
        ConnectionChanged?.Invoke();
    }

    private void ClearRemotePeers()
    {
        _shortToId.Clear();
        foreach (string id in RemotePeers.Keys.ToList())
        {
            RemotePeerLeft?.Invoke(id);
        }
        RemotePeers.Clear();
    }

    public void SendChat(string channel, string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        string clean = message.Trim();
        Color col = channel switch
        {
            "파티" => new Color("8fd8ff"),
            "길드" => new Color("86ffb8"),
            "월드" => new Color("ffe478"),
            _ => new Color("f4f6ff"),
        };
        ChatReceived?.Invoke(channel, $"[{channel}] {Nickname}: {clean}", col);

        if (SocketConnected)
        {
            _ws?.SendText("42" + JsonSerializer.Serialize(new object[] { "chat", new { text = clean } }));
        }
        else if (IsEnetOnline)
        {
            Rpc(nameof(RpcBroadcastEnetChat), channel, Nickname, clean);
        }
        else
        {
            _ = SendRestChatAsync(clean);
        }
    }

    public void PushSystemChat(string message) => ChatReceived?.Invoke("시스템", message, new Color("ffd89c"));
    public void PushChat(string channel, string message, Color color) => ChatReceived?.Invoke(channel, $"[{channel}] {message}", color);

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    private void RpcSyncEnetState(string nick, string guild, string stageId, int level, Vector2 pos, bool flipH)
    {
        string id = "enet:" + Multiplayer.GetRemoteSenderId();
        var state = new RemotePeerState(id, (int)Multiplayer.GetRemoteSenderId(), nick, guild, stageId, level, pos, flipH, "lilac.png");
        RemotePeers[id] = state;
        RemotePeerUpdated?.Invoke(state);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = false, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcBroadcastEnetChat(string channel, string senderNick, string message)
    {
        ChatReceived?.Invoke(channel, $"[{channel}] {senderNick}: {message}", new Color("f4f6ff"));
    }

    private void OnEnetPeerConnected(long id) => PushChat("월드", $"LAN 모험가(#{id}) 접속!", new Color("ffe478"));
    private void OnEnetPeerDisconnected(long id)
    {
        string key = "enet:" + id;
        if (RemotePeers.Remove(key)) RemotePeerLeft?.Invoke(key);
        ConnectionChanged?.Invoke();
    }
    private void OnEnetConnected() { StatusText = "LAN 멀티플레이 연결됨"; ConnectionChanged?.Invoke(); }
    private void OnEnetFailed() { Disconnect(); PushSystemChat("[LAN] 서버 연결 실패"); }
    private void OnEnetServerDisconnected() { Disconnect(); PushSystemChat("[LAN] 서버 연결 종료"); }
}
