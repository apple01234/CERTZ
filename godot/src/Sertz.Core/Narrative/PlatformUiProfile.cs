namespace Sertz.Core.Narrative;

public enum RuntimePlatformKind
{
    Desktop,
    Mobile,
}

/// <summary>
/// APK(모바일 터치)와 EXE(데스크톱 키보드·마우스) 간 UI·기능 분기 단일 진실 원천.
/// </summary>
public sealed record PlatformUiProfile(
    RuntimePlatformKind Kind,
    bool ShowDisplayModeToggle,
    bool ShowVsyncToggle,
    bool ShowKeyboardHints,
    bool ShowQuitButton,
    bool EnableMouseGazeTracking,
    int[] FpsPresets,
    int MinTouchButtonHeight,
    int MenuPanelWidth,
    string ControlsSectionTitle,
    string HeaderHint,
    string StorageNote)
{
    public static readonly PlatformUiProfile Desktop = new(
        Kind: RuntimePlatformKind.Desktop,
        ShowDisplayModeToggle: true,
        ShowVsyncToggle: true,
        ShowKeyboardHints: true,
        ShowQuitButton: true,
        EnableMouseGazeTracking: true,
        FpsPresets: [0, 60, 90, 120, 144, 165, 240],
        MinTouchButtonHeight: 44,
        MenuPanelWidth: 1020,
        ControlsSectionTitle: "키보드 · 마우스",
        HeaderHint: "Tab   항목 이동       ← →   값 변경       Enter   선택",
        StorageNote: "변경 사항은 이 PC에 저장됩니다.");

    public static readonly PlatformUiProfile Mobile = new(
        Kind: RuntimePlatformKind.Mobile,
        ShowDisplayModeToggle: false,
        ShowVsyncToggle: false,
        ShowKeyboardHints: false,
        ShowQuitButton: false,
        EnableMouseGazeTracking: false,
        FpsPresets: [0, 30, 60],
        MinTouchButtonHeight: 54,
        MenuPanelWidth: 740,
        ControlsSectionTitle: "터치 조작",
        HeaderHint: "항목을 터치해 설정을 변경하세요",
        StorageNote: "변경 사항은 이 기기에 저장됩니다.");

    public static PlatformUiProfile For(bool isMobile) => isMobile ? Mobile : Desktop;
}
