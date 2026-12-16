// SERTZ — 기억의 서약 Windows x64 Native Launcher.
// Serves the bundled C++ WASM game (app/) on localhost with a fixed port for persistent saves
// and opens it in a dedicated chromeless desktop window via Edge/Chrome App Mode.
#ifndef UNICODE
#define UNICODE
#endif
#ifndef _UNICODE
#define _UNICODE
#endif
#define WIN32_LEAN_AND_MEAN
#include <winsock2.h>
#include <ws2tcpip.h>
#include <windows.h>
#include <shellapi.h>
#include <cstdio>
#include <cstring>
#include <cwchar>
#include <string>
#include <vector>

namespace {

std::wstring gAppRoot;
SOCKET gListenSock = INVALID_SOCKET;
volatile LONG gRunning = 1;

std::wstring getExeDir() {
 wchar_t buf[MAX_PATH] = {};
 DWORD n = GetModuleFileNameW(nullptr, buf, MAX_PATH);
 while (n > 0 && buf[n - 1] != L'\\' && buf[n - 1] != L'/') --n;
 return std::wstring(buf, n);
}

const char* mimeType(const std::wstring& path) {
 auto pos = path.rfind(L'.');
 if (pos == std::wstring::npos) return "application/octet-stream";
 std::wstring ext = path.substr(pos);
 for (auto& c : ext) if (c >= L'A' && c <= L'Z') c = static_cast<wchar_t>(c - L'A' + L'a');
 if (ext == L".html") return "text/html; charset=utf-8";
 if (ext == L".css") return "text/css; charset=utf-8";
 if (ext == L".js" || ext == L".mjs") return "application/javascript; charset=utf-8";
 if (ext == L".json") return "application/json; charset=utf-8";
 if (ext == L".wasm") return "application/wasm";
 if (ext == L".png") return "image/png";
 if (ext == L".webp") return "image/webp";
 if (ext == L".svg") return "image/svg+xml";
 if (ext == L".woff2") return "font/woff2";
 if (ext == L".txt") return "text/plain; charset=utf-8";
 return "application/octet-stream";
}

std::string urlDecode(const std::string& s) {
 std::string out;
 out.reserve(s.size());
 for (size_t i = 0; i < s.size(); ++i) {
  if (s[i] == '%' && i + 2 < s.size()) {
   char hex[3] = {s[i + 1], s[i + 2], 0};
   out.push_back(static_cast<char>(std::strtol(hex, nullptr, 16)));
   i += 2;
  } else if (s[i] == '+') {
   out.push_back(' ');
  } else {
   out.push_back(s[i]);
  }
 }
 return out;
}

std::wstring utf8ToWide(const std::string& s) {
 if (s.empty()) return {};
 int n = MultiByteToWideChar(CP_UTF8, 0, s.data(), static_cast<int>(s.size()), nullptr, 0);
 std::wstring out(static_cast<size_t>(n), L'\0');
 MultiByteToWideChar(CP_UTF8, 0, s.data(), static_cast<int>(s.size()), out.data(), n);
 return out;
}

void sendAll(SOCKET sock, const char* data, size_t len) {
 size_t sent = 0;
 while (sent < len) {
  int r = send(sock, data + sent, static_cast<int>(len - sent), 0);
  if (r <= 0) break;
  sent += static_cast<size_t>(r);
 }
}

DWORD WINAPI handleClient(LPVOID param) {
 SOCKET client = reinterpret_cast<SOCKET>(param);
 DWORD timeout = 4000;
 setsockopt(client, SOL_SOCKET, SO_RCVTIMEO, reinterpret_cast<const char*>(&timeout), sizeof(timeout));
 char req[4096];
 int n = recv(client, req, sizeof(req) - 1, 0);
 if (n <= 0) { closesocket(client); return 0; }
 req[n] = 0;

 // Parse "GET /path HTTP/1.1"
 char method[16] = {}, rawPath[2048] = {};
 if (std::sscanf(req, "%15s %2047s", method, rawPath) != 2 || std::strcmp(method, "GET") != 0) {
  const char* resp = "HTTP/1.1 405 Method Not Allowed\r\nConnection: close\r\nContent-Length: 0\r\n\r\n";
  sendAll(client, resp, std::strlen(resp));
  closesocket(client);
  return 0;
 }

 std::string pathStr = rawPath;
 auto qpos = pathStr.find('?');
 if (qpos != std::string::npos) pathStr.resize(qpos);
 pathStr = urlDecode(pathStr);
 if (pathStr == "/" || pathStr.empty()) pathStr = "/index.html";

 if (pathStr.find("..") != std::string::npos || pathStr[0] != '/') {
  const char* resp = "HTTP/1.1 403 Forbidden\r\nConnection: close\r\nContent-Length: 0\r\n\r\n";
  sendAll(client, resp, std::strlen(resp));
  closesocket(client);
  return 0;
 }

 std::wstring rel = utf8ToWide(pathStr.substr(1));
 for (auto& c : rel) if (c == L'/') c = L'\\';
 std::wstring full = gAppRoot + rel;

 HANDLE hf = CreateFileW(full.c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
 if (hf == INVALID_HANDLE_VALUE) {
  const char* resp = "HTTP/1.1 404 Not Found\r\nConnection: close\r\nContent-Length: 0\r\n\r\n";
  sendAll(client, resp, std::strlen(resp));
  closesocket(client);
  return 0;
 }

 LARGE_INTEGER sz = {};
 GetFileSizeEx(hf, &sz);
 size_t len = static_cast<size_t>(sz.QuadPart);
 std::vector<char> body(len);
 DWORD rd = 0;
 if (len > 0) ReadFile(hf, body.data(), static_cast<DWORD>(len), &rd, nullptr);
 CloseHandle(hf);

 char hdr[512];
 int hlen = std::snprintf(hdr, sizeof(hdr),
  "HTTP/1.1 200 OK\r\nContent-Type: %s\r\nContent-Length: %llu\r\nCache-Control: no-cache\r\nConnection: close\r\n\r\n",
  mimeType(full), static_cast<unsigned long long>(rd));
 sendAll(client, hdr, static_cast<size_t>(hlen));
 if (rd > 0) sendAll(client, body.data(), rd);
 closesocket(client);
 return 0;
}

DWORD WINAPI serverThread(LPVOID) {
 while (InterlockedCompareExchange(&gRunning, 1, 1) == 1) {
  SOCKET client = accept(gListenSock, nullptr, nullptr);
  if (client == INVALID_SOCKET) break;
  HANDLE h = CreateThread(nullptr, 0, handleClient, reinterpret_cast<LPVOID>(client), 0, nullptr);
  if (h) CloseHandle(h);
  else closesocket(client);
 }
 return 0;
}

bool fileExists(const std::wstring& p) {
 DWORD a = GetFileAttributesW(p.c_str());
 return a != INVALID_FILE_ATTRIBUTES && !(a & FILE_ATTRIBUTE_DIRECTORY);
}

std::wstring findBrowserExe() {
 const wchar_t* candidates[] = {
  L"C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe",
  L"C:\\Program Files\\Microsoft\\Edge\\Application\\msedge.exe",
  L"C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe",
  L"C:\\Program Files (x86)\\Google\\Chrome\\Application\\chrome.exe",
 };
 for (const wchar_t* c : candidates) if (fileExists(c)) return c;
 wchar_t localApp[MAX_PATH] = {};
 if (GetEnvironmentVariableW(L"LOCALAPPDATA", localApp, MAX_PATH)) {
  std::wstring edge = std::wstring(localApp) + L"\\Microsoft\\Edge\\Application\\msedge.exe";
  if (fileExists(edge)) return edge;
  std::wstring chrome = std::wstring(localApp) + L"\\Google\\Chrome\\Application\\chrome.exe";
  if (fileExists(chrome)) return chrome;
 }
 return {};
}

} // namespace

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR, int) {
 std::wstring exeDir = getExeDir();
 gAppRoot = exeDir + L"app\\";
 if (!fileExists(gAppRoot + L"index.html")) {
  MessageBoxW(nullptr, L"app\\index.html 파일을 찾을 수 없습니다.\n압축을 모두 푼 뒤 SERTZ-Oath.exe를 실행해 주세요.", L"SERTZ — 기억의 서약", MB_OK | MB_ICONERROR);
  return 1;
 }

 WSADATA wsa = {};
 if (WSAStartup(MAKEWORD(2, 2), &wsa) != 0) return 1;

 gListenSock = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
 if (gListenSock == INVALID_SOCKET) { WSACleanup(); return 1; }

 sockaddr_in addr = {};
 addr.sin_family = AF_INET;
 addr.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
 addr.sin_port = htons(18765);
 if (bind(gListenSock, reinterpret_cast<sockaddr*>(&addr), sizeof(addr)) != 0) {
  addr.sin_port = 0; // Fallback to any free port
  if (bind(gListenSock, reinterpret_cast<sockaddr*>(&addr), sizeof(addr)) != 0) {
   closesocket(gListenSock); WSACleanup(); return 1;
  }
 }
 int addrLen = sizeof(addr);
 getsockname(gListenSock, reinterpret_cast<sockaddr*>(&addr), &addrLen);
 unsigned short port = ntohs(addr.sin_port);

 if (listen(gListenSock, SOMAXCONN) != 0) {
  closesocket(gListenSock); WSACleanup(); return 1;
 }

 HANDLE hSrv = CreateThread(nullptr, 0, serverThread, nullptr, 0, nullptr);

 wchar_t url[128];
 std::swprintf(url, 128, L"http://127.0.0.1:%u/", port);

 std::wstring browser = findBrowserExe();
 if (!browser.empty()) {
  std::wstring profileDir = exeDir + L"save_profile";
  CreateDirectoryW(profileDir.c_str(), nullptr);
  std::wstring cmd = L"\"" + browser + L"\" --app=" + url +
   L" --window-size=1280,760 --no-first-run --no-default-browser-check --disable-features=TranslateUI --user-data-dir=\"" + profileDir + L"\"";
  std::vector<wchar_t> cmdBuf(cmd.begin(), cmd.end());
  cmdBuf.push_back(L'\0');

  STARTUPINFOW si = {};
  si.cb = sizeof(si);
  PROCESS_INFORMATION pi = {};
  if (CreateProcessW(browser.c_str(), cmdBuf.data(), nullptr, nullptr, FALSE, 0, nullptr, exeDir.c_str(), &si, &pi)) {
   WaitForSingleObject(pi.hProcess, INFINITE);
   CloseHandle(pi.hProcess);
   CloseHandle(pi.hThread);
  } else {
   ShellExecuteW(nullptr, L"open", url, nullptr, nullptr, SW_SHOWNORMAL);
   MessageBoxW(nullptr, L"기본 브라우저에서 게임이 열렸습니다.\n게임을 마친 뒤 이 창을 닫으면 종료됩니다.", L"SERTZ — 기억의 서약", MB_OK);
  }
 } else {
  ShellExecuteW(nullptr, L"open", url, nullptr, nullptr, SW_SHOWNORMAL);
  MessageBoxW(nullptr, L"기본 브라우저에서 게임이 열렸습니다.\n게임을 마친 뒤 이 창을 닫으면 종료됩니다.", L"SERTZ — 기억의 서약", MB_OK);
 }

 InterlockedExchange(&gRunning, 0);
 closesocket(gListenSock);
 if (hSrv) { WaitForSingleObject(hSrv, 1500); CloseHandle(hSrv); }
 WSACleanup();
 return 0;
}
