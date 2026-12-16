using System.Windows;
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
    /// <remarks>
    /// 目标属性是依赖属性时必须由扩展自己建立绑定：XAML 解析器只对花括号里直接写出的
    /// <c>{Binding}</c> 走 <c>SetBinding</c>，标记扩展的返回值一律被当作普通值交给
    /// <c>SetValue</c>，而 <see cref="Binding"/> 不是 <see cref="Window.Title"/> 这类属性的
    /// 合法值，会抛 <see cref="ArgumentException"/> 并让整个窗口加载失败。
    /// 自己建好绑定后返回 <see cref="DependencyProperty.UnsetValue"/>，解析器才会跳过赋值。
    /// </remarks>
    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var binding = new Binding($"[{Key}]")
        {
            Source = TranslationSource.Instance,
            Mode = BindingMode.OneWay,
        };

        if (serviceProvider?.GetService(typeof(IProvideValueTarget)) is IProvideValueTarget target
            && target.TargetObject is DependencyObject targetObject
            && target.TargetProperty is DependencyProperty targetProperty)
        {
            BindingOperations.SetBinding(targetObject, targetProperty, binding);
            return DependencyProperty.UnsetValue;
        }

        // 目标不是依赖属性（例如键由另一个标记扩展消费）时退回绑定对象。
        return binding;
    }
}
