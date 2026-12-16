using System.ComponentModel;
using GlassDesk.Core.Localization;

namespace GlassDesk.UI.Localization;

/// <summary>
/// 供 XAML 绑定界面文案的单例，并在语言切换时通知全部绑定刷新。
/// </summary>
/// <remarks>
/// 用法：<c>Text="{Binding [App.Settings], Source={x:Static localization:TranslationSource.Instance}}"</c>，
/// 其中 <c>localization</c> 指向 <c>clr-namespace:GlassDesk.UI.Localization;assembly=GlassDesk.UI</c>。
/// 索引器只对已建表的键使用；未翻译的界面继续写字面量，
/// 这样缺表时不会把语义键显示给用户。
/// </remarks>
public sealed class TranslationSource : INotifyPropertyChanged
{
    /// <summary>全局唯一实例，XAML 通过 <c>x:Static</c> 引用它。</summary>
    public static TranslationSource Instance { get; } = new();

    private TranslationSource()
    {
    }

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>按语义键取当前语言的文案；中文取自中文表，缺表时才回落到键名。</summary>
    /// <param name="key">语义键，与英文表和中文表共用。</param>
    public string this[string key] => TranslationCatalog.Get(key);

    /// <summary>切换界面语言并通知所有绑定刷新。</summary>
    /// <param name="language">目标语言。</param>
    public void Apply(AppLanguage language)
    {
        TranslationCatalog.Current = language;
        // 索引器绑定的刷新名是 "Item[]"；再补一次 null 覆盖整体重读。
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }
}
