using System.Globalization;
using System.Runtime.InteropServices;

namespace GlassDesk.Platform.Shell;

/// <summary>一个已安装的键盘布局，也就是 macOS 说的「输入源」。</summary>
/// <param name="Handle">布局句柄（<c>HKL</c>），用于切回该布局。</param>
/// <param name="LanguageId">布局的语言 ID（<c>LANGID</c>）。</param>
/// <param name="Name">可读名称，用于提示与面板列表。</param>
public sealed record InputSourceInfo(nint Handle, ushort LanguageId, string Name)
{
  /// <summary>菜单栏上的短标签，例如「中」「EN」「あ」。</summary>
  public string Tag => InputSource.ShortTag(LanguageId);
}

/// <summary>
/// 读取与切换当前键盘布局，供菜单栏输入法指示器使用。
/// </summary>
/// <remarks>
/// 全部基于 Win32 的键盘布局接口，不依赖 TSF/IME 的进程内上下文，
/// 因此对本进程之外的前台窗口同样有效——指示器要反映的是「当前应用」的输入源。
/// </remarks>
public static class InputSource
{
  /// <summary>
  /// 读取指定窗口线程正在使用的输入源。窗口句柄应为前台应用窗口；
  /// 传 0 或线程不可用时返回 <c>null</c>。
  /// </summary>
  public static InputSourceInfo? Read(nint window)
  {
    if (window == 0) return null;
    var thread = GetWindowThreadProcessId(window, out _);
    return thread == 0 ? null : Describe(GetKeyboardLayout(thread));
  }

  /// <summary>系统里所有已安装的键盘布局，用于在面板中切换。</summary>
  public static IReadOnlyList<InputSourceInfo> Installed()
  {
    var count = GetKeyboardLayoutList(0, null);
    if (count <= 0) return [];
    var handles = new nint[count];
    count = GetKeyboardLayoutList(count, handles);
    var sources = new List<InputSourceInfo>(count);
    for (var index = 0; index < count; index++)
      if (Describe(handles[index]) is { } source) sources.Add(source);
    return sources;
  }

  /// <summary>
  /// 请求指定窗口切换到目标输入源。切换由系统异步完成，这里只负责投递请求，
  /// 因此调用方应把 <paramref name="window"/> 传成前台应用窗口而不是本进程窗口。
  /// </summary>
  public static bool SwitchTo(nint window, InputSourceInfo source)
    => source.Handle != 0
      && window != 0
      && PostMessage(window, 0x0050 /* WM_INPUTLANGCHANGEREQUEST */, 0,
        source.Handle);

  internal static string ShortTag(ushort languageId) =>
    TryCulture(languageId)?.TwoLetterISOLanguageName switch
    {
      "zh" => "中",
      "ja" => "あ",
      "ko" => "한",
      null => languageId.ToString("X4", CultureInfo.InvariantCulture),
      var code => code.ToUpperInvariant(),
    };

  private static InputSourceInfo? Describe(nint handle)
  {
    if (handle == 0) return null;
    // HKL 的低字是 LANGID；其余位是设备/布局细节，指示器用不到。
    var languageId = (ushort)((ulong)handle & 0xFFFF);
    if (languageId == 0) return null;
    var culture = TryCulture(languageId);
    return new InputSourceInfo(handle, languageId,
      culture?.DisplayName ?? $"键盘布局 {languageId:X4}");
  }

  private static CultureInfo? TryCulture(ushort languageId)
  {
    try { return CultureInfo.GetCultureInfo(languageId); }
    catch (CultureNotFoundException) { return null; }
  }

  [DllImport("user32.dll")]
  private static extern nint GetKeyboardLayout(uint threadId);

  [DllImport("user32.dll")]
  private static extern int GetKeyboardLayoutList(int count, nint[]? list);

  [DllImport("user32.dll")]
  private static extern uint GetWindowThreadProcessId(nint window,
    out uint processId);

  [DllImport("user32.dll", SetLastError = true)]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static extern bool PostMessage(nint window, uint message, nuint wparam,
    nint lparam);
}
