namespace GlassDesk.Core.Localization;

/// <summary>界面语言。</summary>
/// <remarks>
/// 持久化的取值，枚举成员不要重排或改名：旧设置文件按名字反序列化。
/// </remarks>
public enum AppLanguage
{
    /// <summary>跟随系统显示语言。</summary>
    System = 0,

    /// <summary>简体中文。</summary>
    SimplifiedChinese = 1,

    /// <summary>英文。</summary>
    English = 2,
}
