using System.Runtime.InteropServices;

namespace GlassDesk.Platform.Shell;

/// <summary>
/// Apple 菜单使用的电源与会话命令：睡眠、重新启动、关机、锁定与注销。
/// </summary>
/// <remarks>
/// 关机、重启与注销需要 <c>SeShutdownPrivilege</c>：普通进程的令牌里通常已经有
/// 这一项，只是未启用，所以先调整自己的令牌再调用 <c>ExitWindowsEx</c>。
/// 任何一步失败都返回 <c>false</c>，由调用方决定如何提示用户，绝不静默吞掉——
/// 用户点了「关机」却什么都没发生是最糟的结果。
/// </remarks>
public static class PowerCommands
{
  /// <summary>锁定当前工作站。</summary>
  public static bool Lock() => Safe(LockWorkStation);

  /// <summary>进入睡眠（挂起）。</summary>
  public static bool Sleep() => Safe(() => SetSuspendState(false, false, false));

  /// <summary>重新启动（应用未保存的内容由系统提示）。</summary>
  public static bool Restart() => ExitWindows(0x00000002u);

  /// <summary>关机。</summary>
  public static bool Shutdown() => ExitWindows(0x00000008u);

  /// <summary>注销当前用户。</summary>
  public static bool SignOut() => ExitWindows(0x00000000u);

  private static bool ExitWindows(uint flags)
    => TryEnableShutdownPrivilege() && Safe(() => ExitWindowsEx(flags, 0));

  private static bool Safe(Func<bool> action)
  {
    try { return action(); }
    catch (Exception error) when (error is DllNotFoundException
      or EntryPointNotFoundException)
    {
      return false;
    }
  }

  private static bool TryEnableShutdownPrivilege()
  {
    // TOKEN_QUERY | TOKEN_ADJUST_PRIVILEGES
    if (!OpenProcessToken(GetCurrentProcess(), 0x0008 | 0x0020, out var token))
      return false;
    try
    {
      if (!LookupPrivilegeValue(null, "SeShutdownPrivilege", out var luid))
        return false;
      var privileges = new TokenPrivileges
      {
        PrivilegeCount = 1,
        Privileges = new LuidAndAttributes
        {
          Luid = luid,
          Attributes = 0x00000002, // SE_PRIVILEGE_ENABLED
        },
      };
      // 即使调用成功，也可能一个权限都没改动；此时 GetLastError 是
      // ERROR_NOT_ALL_ASSIGNED，必须查出来。
      return AdjustTokenPrivileges(token, false, ref privileges, 0, 0, 0)
        && Marshal.GetLastWin32Error() == 0;
    }
    finally { CloseHandle(token); }
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct Luid
  {
    public uint LowPart;
    public int HighPart;
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct LuidAndAttributes
  {
    public Luid Luid;
    public uint Attributes;
  }

  // 这里固定只启用一项权限，所以把数组内联成单个元素即可。
  [StructLayout(LayoutKind.Sequential)]
  private struct TokenPrivileges
  {
    public uint PrivilegeCount;
    public LuidAndAttributes Privileges;
  }

  [DllImport("user32.dll", SetLastError = true)]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static extern bool LockWorkStation();

  [DllImport("user32.dll", SetLastError = true)]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static extern bool ExitWindowsEx(uint flags, uint reason);

  [DllImport("powrprof.dll", SetLastError = true)]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static extern bool SetSuspendState(bool hibernate, bool forceCritical,
    bool disableWakeEvent);

  [DllImport("advapi32.dll", SetLastError = true)]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static extern bool OpenProcessToken(nint process, uint access,
    out nint token);

  [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static extern bool LookupPrivilegeValue(string? system, string name,
    out Luid luid);

  [DllImport("advapi32.dll", SetLastError = true)]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static extern bool AdjustTokenPrivileges(nint token, bool disableAll,
    ref TokenPrivileges newState, uint bufferLength, nint previousState,
    nint returnLength);

  [DllImport("kernel32.dll")]
  private static extern nint GetCurrentProcess();

  [DllImport("kernel32.dll", SetLastError = true)]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static extern bool CloseHandle(nint handle);
}
