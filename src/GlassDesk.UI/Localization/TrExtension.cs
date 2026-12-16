using System.Windows.Data;
using System.Windows.Markup;

namespace GlassDesk.UI.Localization;

/// <summary>
/// XAML 中取界面文案的简写：<c>Text="{localization:Tr Settings.Appearance}"</c>。
/// </summary>
/// <remarks>
/// 内部生成指向 <see cref="TranslationSource.Instance"/> 索引器的只读绑定，
/// 所以语言切换时由绑定系统自动刷新，界面不需要重建。
/// 只对已经提供英文表的键使用；未翻译的界面继续写字面量。
/// </remarks>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TrExtension : MarkupExtension
{
    /// <summary>供 XAML 以属性语法赋值时使用的无参构造函数。</summary>
    public TrExtension()
    {
    }

    /// <summary>按语义键创建扩展；<c>{localization:Tr Key}</c> 使用这个构造函数。</summary>
    /// <param name="key">语义键，与英文表中的键一致。</param>
    public TrExtension(string key) => Key = key;

    /// <summary>语义键。</summary>
    [ConstructorArgument("key")]
    public string Key { get; set; } = string.Empty;

    /// <inheritdoc />
    public override object ProvideValue(IServiceProvider serviceProvider)
        => new Binding($"[{Key}]") { Source = TranslationSource.Instance, Mode = BindingMode.OneWay };
}
