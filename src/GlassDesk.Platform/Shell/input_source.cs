using System.Globalization;
using System.Runtime.InteropServices;

namespace GlassDesk.Platform.Shell;

/// <summary>一个已安装的键盘布局，也就是 macOS 说的「输入源」。</summary>
/// <param name="Handle">布局句柄（<c>HKL</c>），用于切回该布局。</param>
/// <param name="LanguageId">布局的语言 ID（<c>LANGID</c>）。</param>
/// <param name="Name">可读名称，用于提示与面板列表。</param>
/// <param name="ImeNativeMode">
/// CJK 输入法是否处于「母语」输入模式（中文输入法即中文输入）。
/// 非 CJK 布局恒为 <c>true</c>；中文输入法切到英文输入时为 <c>false</c>，
/// 此时菜单栏标签应显示 <c>EN</c> 而不是 <c>中</c>。
/// </param>
public sealed record InputSourceInfo(nint Handle, ushort LanguageId, string Name,
  bool ImeNativeMode)
{
  /// <summary>菜单栏上的短标签，例如「中」「EN」「あ」。</summary>
  public string Tag => InputSource.ShortTag(LanguageId, ImeNativeMode);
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
    if (thread == 0) return null;
    var handle = GetKeyboardLayout(thread);
    return Describe(handle, IsImeNativeMode(window, handle));
  }

  /// <summary>系统里所有已安装的键盘布局，用于在面板中切换。</summary>
  public static IReadOnlyList<InputSourceInfo> Installed()
  {
    var count = GetKeyboardLayoutList(0, null);
    if (count <= 0) return [];
    var handles = new nint[count];
    count = GetKeyboardLayoutList(count, handles);
    var sources = new List<InputSourceInfo>(count);
    // Installed 不绑定具体窗口，无法读取 IME 模式，默认母语模式。
    for (var index = 0; index < count; index++)
      if (Describe(handles[index], true) is { } source) sources.Add(source);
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

  internal static string ShortTag(ushort languageId, bool imeNativeMode) =>
    TryCulture(languageId)?.TwoLetterISOLanguageName switch
    {
      "zh" => imeNativeMode ? "中" : "EN",
      "ja" => imeNativeMode ? "あ" : "EN",
      "ko" => imeNativeMode ? "한" : "EN",
      null => languageId.ToString("X4", CultureInfo.InvariantCulture),
      var code => code.ToUpperInvariant(),
    };

  private static InputSourceInfo? Describe(nint handle, bool imeNativeMode)
  {
    if (handle == 0) return null;
    // HKL 的低字是 LANGID；其余位是设备/布局细节，指示器用不到。
    var languageId = (ushort)((ulong)handle & 0xFFFF);
    if (languageId == 0) return null;
    var culture = TryCulture(languageId);
    return new InputSourceInfo(handle, languageId,
      culture?.DisplayName ?? $"键盘布局 {languageId:X4}", imeNativeMode);
  }

  /// <summary>
  /// 读取指定窗口当前的 IME 转换状态，判断 CJK 输入法是否处于母语输入模式。
  /// </summary>
  /// <remarks>
  /// <para>
  /// 中文输入法（如微软拼音）的中英文模式共用同一个 HKL，只有读取 IME 转换状态的
  /// <c>IME_CMODE_NATIVE</c> 位才能区分，否则标签永远显示「中」。
  /// </para>
  /// <para>
  /// <b>必须走「默认 IME 窗口」这条路。</b><c>ImmGetContext</c> 的输入上下文（<c>HIMC</c>）
  /// 按线程绑定，对前台窗口（属于别的进程/线程）恒返回 0——这正是此前中英文切换
  /// 识别不出来、恒显示「中」的根因。改为先取该窗口的默认 IME 窗口
  /// （<c>ImmGetDefaultIMEWnd</c>，系统级句柄，可跨进程），再用
  /// <c>WM_IME_CONTROL/IMC_GETCONVERSIONMODE</c> 查询转换状态。
  /// </para>
  /// <para>
  /// 非 CJK 布局没有中英文之分，恒按母语模式处理。
  /// </para>
  /// </remarks>
  private static bool IsImeNativeMode(nint window, nint handle)
  {
    // 只对 CJK 语言检查 IME 状态；其他布局没有中英文之分。
    var languageId = (ushort)((ulong)handle & 0xFFFF);
    var iso = TryCulture(languageId)?.TwoLetterISOLanguageName;
    if (iso is not ("zh" or "ja" or "ko")) return true;

    var imeWindow = ImmGetDefaultIMEWnd(window);
    if (imeWindow != 0
      // 用带超时的 SendMessage：目标应用无响应时不会把菜单栏的定时器拖死。
      && SendMessageTimeout(imeWindow, WmImeControl, ImeControlGetConversionMode, 0,
        SmtoAbortIfHung, ImeQueryTimeoutMilliseconds, out var mode) != 0)
    {
      // IME_CMODE_NATIVE 位表示母语输入模式（中文输入法即中文输入）；
      // 该位未设置时为英文（字母）输入模式。
      return ((uint)mode & ImeCmodeNative) != 0;
    }

    // 拿不到默认 IME 窗口（少数宿主没有 IME）时的退化路径：只在同线程窗口上有效。
    var himc = ImmGetContext(window);
    if (himc == 0) return true;
    try
    {
      if (ImmGetConversionStatus(himc, out var conversion, out _))
        return (conversion & ImeCmodeNative) != 0;
      // 部分新式 IME 不提供转换状态，退而检查 IME 是否打开：
      // 打开视为母语模式，关闭（直接输入）视为英文模式。
      return ImmGetOpenStatus(himc);
    }
    finally { ImmReleaseContext(window, himc); }
  }

  private const uint ImeCmodeNative = 0x00000001;
  private const uint WmImeControl = 0x0283;
  private const uint ImeControlGetConversionMode = 0x0001;
  private const uint SmtoAbortIfHung = 0x0002;
  private const uint ImeQueryTimeoutMilliseconds = 200;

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

  [DllImport("imm32.dll")]
  private static extern nint ImmGetContext(nint hwnd);

  /// <summary>取窗口所属线程的默认 IME 窗口（系统级句柄，可跨进程查询）。</summary>
  [DllImport("imm32.dll")]
  private static extern nint ImmGetDefaultIMEWnd(nint hwnd);

  [DllImport("user32.dll", SetLastError = true)]
  private static extern nint SendMessageTimeout(nint hwnd, uint message, nuint wparam,
    nint lparam, uint flags, uint timeout, out nuint result);

  [DllImport("imm32.dll")]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static extern bool ImmReleaseContext(nint hwnd, nint himc);

  [DllImport("imm32.dll")]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static extern bool ImmGetOpenStatus(nint himc);

  [DllImport("imm32.dll")]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static extern bool ImmGetConversionStatus(nint himc,
    out uint conversion, out uint sentence);
}
