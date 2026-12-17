using System.Runtime.InteropServices;
using GlassDesk.Platform.Interop;

namespace GlassDesk.Platform.Shell;

/// <summary>一个系统播放设备（输出端点）的摘要。</summary>
/// <param name="Id">端点的持久 id，用于打开音量与切换默认输出。</param>
/// <param name="Name">面向用户的名称（<c>PKEY_Device_FriendlyName</c>）。</param>
/// <param name="IsDefault">是否是当前的系统默认输出设备。</param>
public sealed record AudioOutputDevice(string Id, string Name, bool IsDefault);

/// <summary>音量面板枚举播放设备、读写所选设备的音量，关闭面板即释放 COM 引用。</summary>
public sealed class SystemVolume : IDisposable
{
  /// <summary>数据流方向：播放（输出）。</summary>
  private const int FlowRender = 0;

  /// <summary>角色：多媒体——与系统主音量控件共用同一个默认输出设备。</summary>
  private const int RoleMultimedia = 1;

  /// <summary><c>DEVICE_STATE_ACTIVE</c>。</summary>
  private const uint DeviceStateActive = 0x1;

  /// <summary><c>CLSCTX_ALL</c>。</summary>
  private const uint ClassContextAll = 23;

  /// <summary><c>STGM_READ</c>。</summary>
  private const uint StorageRead = 0;

  /// <summary><c>PKEY_Device_FriendlyName</c>。</summary>
  private static readonly PropertyKey DeviceFriendlyName = new(
    new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 14);

  private IEndpointVolume? endpoint_;

  private SystemVolume(IEndpointVolume endpoint) => endpoint_ = endpoint;

  /// <summary>系统默认输出设备的音量控制会话。</summary>
  public static SystemVolume? Open() => Open(null);

  /// <summary>
  /// 指定输出设备的音量控制会话。<paramref name="deviceId"/> 为空时取系统默认输出。
  /// </summary>
  public static SystemVolume? Open(string? deviceId)
  {
    var clsid = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
    var iid = typeof(IDeviceEnumerator).GUID;
    if (CoCreateInstance(in clsid, 0, ClassContextAll, in iid, out var devices) < 0)
      return null;
    IDevice? device = null;
    try
    {
      if (string.IsNullOrEmpty(deviceId))
      {
        if (devices.GetDefaultAudioEndpoint(FlowRender, RoleMultimedia, out device) < 0) return null;
      }
      else if (devices.GetDevice(deviceId, out device) < 0)
      {
        return null;
      }

      var volumeId = typeof(IEndpointVolume).GUID;
      return device is not null && device.Activate(in volumeId, ClassContextAll, 0, out var volume) >= 0
        ? new SystemVolume(volume) : null;
    }
    finally
    {
      if (device is not null) Marshal.ReleaseComObject(device);
      Marshal.ReleaseComObject(devices);
    }
  }

  /// <summary>枚举所有活动播放设备，并标出当前系统默认输出。</summary>
  /// <remarks>没有可用设备、或音频子系统不可用时返回空列表，界面据此显示禁用状态。</remarks>
  public static IReadOnlyList<AudioOutputDevice> EnumerateOutputs()
  {
    var results = new List<AudioOutputDevice>();
    var clsid = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
    var iid = typeof(IDeviceEnumerator).GUID;
    if (CoCreateInstance(in clsid, 0, ClassContextAll, in iid, out var devices) < 0)
      return results;
    try
    {
      var defaultId = ReadDefaultDeviceId(devices);

      if (devices.EnumAudioEndpoints(FlowRender, DeviceStateActive, out var collection) < 0
          || collection is null)
        return results;
      try
      {
        if (collection.GetCount(out var count) < 0) return results;
        for (uint index = 0; index < count; index++)
        {
          if (collection.Item(index, out var device) < 0 || device is null) continue;
          try
          {
            var id = ReadDeviceId(device);
            if (string.IsNullOrEmpty(id)) continue;
            results.Add(new AudioOutputDevice(
              id, ReadFriendlyName(device) ?? id, id == defaultId));
          }
          finally { Marshal.ReleaseComObject(device); }
        }
      }
      finally { Marshal.ReleaseComObject(collection); }
    }
    finally { Marshal.ReleaseComObject(devices); }
    return results;
  }

  /// <summary>
  /// 把 <paramref name="deviceId"/> 设为系统默认输出设备。
  /// </summary>
  /// <remarks>
  /// 走未公开的 <c>IPolicyConfig::SetDefaultEndpoint</c>——这是 Windows 自己切换默认播放设备
  /// 用的接口；三个角色（控制台 / 多媒体 / 通信）都设一遍，系统各处的「默认设备」才会真正跟着变。
  /// </remarks>
  public static bool SetDefaultOutput(string deviceId)
  {
    if (string.IsNullOrEmpty(deviceId)) return false;
    var clsid = new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9");
    var iid = typeof(IPolicyConfig).GUID;
    if (CoCreateInstancePolicyConfig(in clsid, 0, ClassContextAll, in iid, out var policy) < 0)
      return false;
    try
    {
      var success = true;
      for (var role = 0; role <= 2; role++)
        if (policy.SetDefaultEndpoint(deviceId, role) < 0) success = false;
      return success;
    }
    finally { Marshal.ReleaseComObject(policy); }
  }

  public bool TryRead(out float value, out bool muted)
  {
    value = 0;
    muted = false;
    return endpoint_ is { } endpoint
      && endpoint.GetMasterVolumeLevelScalar(out value) >= 0
      && endpoint.GetMute(out muted) >= 0;
  }

  public bool SetLevel(float value)
    => endpoint_?.SetMasterVolumeLevelScalar(value, 0) >= 0;

  public bool SetMuted(bool muted) => endpoint_?.SetMute(muted, 0) >= 0;

  public void Dispose()
  {
    if (endpoint_ is null) return;
    Marshal.ReleaseComObject(endpoint_);
    endpoint_ = null;
  }

  private static string? ReadDefaultDeviceId(IDeviceEnumerator devices)
  {
    if (devices.GetDefaultAudioEndpoint(FlowRender, RoleMultimedia, out var device) < 0
        || device is null)
      return null;
    try { return ReadDeviceId(device); }
    finally { Marshal.ReleaseComObject(device); }
  }

  private static string? ReadDeviceId(IDevice device)
  {
    if (device.GetId(out var pointer) < 0 || pointer == 0) return null;
    try { return Marshal.PtrToStringUni(pointer); }
    finally { Marshal.FreeCoTaskMem(pointer); }
  }

  private static string? ReadFriendlyName(IDevice device)
  {
    if (device.OpenPropertyStore(StorageRead, out var store) < 0 || store is null)
      return null;
    try
    {
      if (store.GetValue(in DeviceFriendlyName, out var value) < 0) return null;
      if (value.Type != VarType.Lpwstr || value.Pointer == 0) return null;
      try { return Marshal.PtrToStringUni(value.Pointer); }
      finally { Marshal.FreeCoTaskMem(value.Pointer); }
    }
    finally { Marshal.ReleaseComObject(store); }
  }

  [DllImport("ole32.dll", ExactSpelling = true)]
  private static extern int CoCreateInstance(in Guid clsid, nint outer,
    uint context, in Guid iid,
    [MarshalAs(UnmanagedType.Interface)] out IDeviceEnumerator devices);

  [DllImport("ole32.dll", ExactSpelling = true)]
  private static extern int CoCreateInstancePolicyConfig(in Guid clsid, nint outer,
    uint context, in Guid iid,
    [MarshalAs(UnmanagedType.Interface)] out IPolicyConfig policy);

  [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),
   InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  private interface IDeviceEnumerator
  {
    [PreserveSig] int EnumAudioEndpoints(int flow, uint mask,
      [MarshalAs(UnmanagedType.Interface)] out IDeviceCollection devices);
    [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role,
      [MarshalAs(UnmanagedType.Interface)] out IDevice device);
    [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id,
      [MarshalAs(UnmanagedType.Interface)] out IDevice device);
    [PreserveSig] int RegisterEndpointNotificationCallback(nint client);
    [PreserveSig] int UnregisterEndpointNotificationCallback(nint client);
  }

  [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),
   InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  private interface IDeviceCollection
  {
    [PreserveSig] int GetCount(out uint count);
    [PreserveSig] int Item(uint index,
      [MarshalAs(UnmanagedType.Interface)] out IDevice device);
  }

  // 保持原生接口的槽位顺序，未使用的前置方法也必须声明。
  [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"),
   InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  private interface IDevice
  {
    [PreserveSig] int Activate(in Guid iid, uint context, nint parameters,
      [MarshalAs(UnmanagedType.Interface)] out IEndpointVolume volume);
    [PreserveSig] int OpenPropertyStore(uint access,
      [MarshalAs(UnmanagedType.Interface)] out IDevicePropertyStore store);
    [PreserveSig] int GetId(out nint id);
    [PreserveSig] int GetState(out uint state);
  }

  // 只读属性存储：声明到 GetValue 为止，与 ShellCom 里那一份同 IID。
  [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),
   InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  private interface IDevicePropertyStore
  {
    [PreserveSig] int GetCount(out uint count);
    [PreserveSig] int GetAt(uint index, out PropertyKey key);
    [PreserveSig] int GetValue(in PropertyKey key, out PropVariant value);
    [PreserveSig] int SetValue(in PropertyKey key, in PropVariant value);
    [PreserveSig] int Commit();
  }

  // 未公开的 IPolicyConfig：切换默认播放设备靠它。槽位顺序即原生 vtable，
  // 用不到的 SetDefaultEndpoint 之前的方法也必须原样占位，否则调用落到错的槽位。
  [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"),
   InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  private interface IPolicyConfig
  {
    [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId,
      out nint format);
    [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId,
      int defaultFormat, out nint format);
    [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId);
    [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string deviceId,
      nint endpointFormat, nint mixFormat);
    [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string deviceId,
      int defaultPeriod, out long minimum, out long maximum);
    [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string deviceId,
      long period);
    [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string deviceId, nint mode);
    [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string deviceId, nint mode);
    [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string deviceId,
      in PropertyKey key, out PropVariant value);
    [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string deviceId,
      in PropertyKey key, in PropVariant value);
    [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId,
      int role);
    [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string deviceId,
      int visible);
  }

  [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),
   InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  private interface IEndpointVolume
  {
    [PreserveSig] int RegisterControlChangeNotify(nint callback);
    [PreserveSig] int UnregisterControlChangeNotify(nint callback);
    [PreserveSig] int GetChannelCount(out uint count);
    [PreserveSig] int SetMasterVolumeLevel(float value, nint context);
    [PreserveSig] int SetMasterVolumeLevelScalar(float value, nint context);
    [PreserveSig] int GetMasterVolumeLevel(out float value);
    [PreserveSig] int GetMasterVolumeLevelScalar(out float value);
    [PreserveSig] int SetChannelVolumeLevel(uint channel, float value,
      nint context);
    [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float value,
      nint context);
    [PreserveSig] int GetChannelVolumeLevel(uint channel, out float value);
    [PreserveSig] int GetChannelVolumeLevelScalar(uint channel,
      out float value);
    [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool muted,
      nint context);
    [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
  }
}
