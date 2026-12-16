using Windows.Devices.Radios;

namespace GlassDesk.Platform.Shell;

/// <summary>蓝牙适配器的粗略状态。</summary>
public enum BluetoothState
{
  /// <summary>没有蓝牙适配器，或系统拒绝本进程读取。</summary>
  Unavailable,

  /// <summary>有适配器但已关闭。</summary>
  Off,

  /// <summary>适配器已打开。</summary>
  On,
}

/// <summary>读取本机蓝牙适配器的开关状态，供菜单栏指示器使用。</summary>
/// <remarks>
/// 走 WinRT 的 <see cref="Radio"/> 投影。未打包进程可能被拒绝访问或长时间无响应，
/// 这两种情况都归为 <see cref="BluetoothState.Unavailable"/>，由调用方隐藏图标——
/// 配件问题绝不能拖累菜单栏其余部分。
/// </remarks>
public static class BluetoothStatus
{
  public static async Task<BluetoothState> ReadAsync()
  {
    try
    {
      using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
      var radios = await Radio.GetRadiosAsync().AsTask(timeout.Token);
      foreach (var radio in radios)
        if (radio.Kind == RadioKind.Bluetooth)
          return radio.State == RadioState.On
            ? BluetoothState.On : BluetoothState.Off;
      return BluetoothState.Unavailable;
    }
    // 只读状态，任何失败都退化为“不可用”而不是抛给菜单栏——未打包进程访问 WinRT
    // 可能抛出的类型并不固定（拒绝访问、投影程序集缺失、适配器枚举超时等），
    // 因此这里刻意不做类型白名单。
    catch (Exception)
    {
      return BluetoothState.Unavailable;
    }
  }

  /// <summary>
  /// 切换蓝牙适配器开关状态。返回是否成功；无适配器或被系统拒绝时返回 false。
  /// </summary>
  public static async Task<bool> SetStateAsync(bool on)
  {
    try
    {
      using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
      var radios = await Radio.GetRadiosAsync().AsTask(timeout.Token);
      foreach (var radio in radios)
      {
        if (radio.Kind != RadioKind.Bluetooth) continue;
        var target = on ? RadioState.On : RadioState.Off;
        if (radio.State == target) return true;
        var result = await radio.SetStateAsync(target)
          .AsTask(timeout.Token);
        return result == RadioAccessStatus.Allowed;
      }
      return false;
    }
    catch (Exception)
    {
      return false;
    }
  }
}
