using System.Runtime.InteropServices;

namespace GlassDesk.Platform.Shell;

/// <summary>一次系统状态采样。任一项读不到时为 <c>null</c>。</summary>
public readonly record struct SystemStatusSnapshot(double? CpuPercent, double MemoryPercent, double? DiskPercent);

/// <summary>
/// CPU、内存与磁盘的即时读数。
/// </summary>
/// <remarks>
/// CPU 占用无法单次读出，必须比较两次 <c>GetSystemTimes</c> 的增量，
/// 因此这里是有状态的采样器：每次读取都与上一次做差。第一次读取没有基准，
/// CPU 项返回 <c>null</c>，调用方按「暂不可用」显示即可。
/// 全部使用 Win32 API，不引入任何第三方或性能计数器依赖。
/// </remarks>
public sealed class SystemMetricsSampler
{
  private ulong _previousIdle;
  private ulong _previousBusy;
  private bool _hasPrevious;

  /// <summary>读取一次 CPU、内存与磁盘占用。</summary>
  public SystemStatusSnapshot Read()
    => new(ReadCpuPercent(), ReadMemoryPercent(), ReadDiskPercent());

  private double? ReadCpuPercent()
  {
    if (!GetSystemTimes(out var idle, out var kernel, out var user)) return null;
    var idleTime = ToUInt64(idle);
    // 内核时间包含空闲时间，所以真正的忙时是「内核 + 用户 − 空闲」。
    var busyTime = ToUInt64(kernel) + ToUInt64(user) - idleTime;
    if (!_hasPrevious)
    {
      _previousIdle = idleTime;
      _previousBusy = busyTime;
      _hasPrevious = true;
      return null;
    }
    var idleDelta = idleTime - _previousIdle;
    var busyDelta = busyTime - _previousBusy;
    _previousIdle = idleTime;
    _previousBusy = busyTime;
    var total = idleDelta + busyDelta;
    if (total == 0) return null;
    return Math.Clamp(busyDelta * 100.0 / total, 0, 100);
  }

  private static double ReadMemoryPercent()
  {
    var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
    return GlobalMemoryStatusEx(ref status) ? Math.Clamp(status.MemoryLoad, 0, 100) : 0;
  }

  private static double? ReadDiskPercent()
  {
    var root = Path.GetPathRoot(Environment.SystemDirectory);
    if (string.IsNullOrEmpty(root)) return null;
    try
    {
      var drive = new DriveInfo(root);
      if (!drive.IsReady || drive.TotalSize <= 0) return null;
      var used = drive.TotalSize - drive.AvailableFreeSpace;
      return Math.Clamp(used * 100.0 / drive.TotalSize, 0, 100);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
    {
      return null;
    }
  }

  private static ulong ToUInt64(in FileTime value) => ((ulong)value.High << 32) | value.Low;

  [StructLayout(LayoutKind.Sequential)]
  private struct FileTime
  {
    public uint Low, High;
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct MemoryStatusEx
  {
    public uint Length, MemoryLoad;
    public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile;
    public ulong TotalVirtual, AvailVirtual, AvailExtendedVirtual;
  }

  [DllImport("kernel32.dll", SetLastError = true)]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);

  [DllImport("kernel32.dll", SetLastError = true)]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
}
