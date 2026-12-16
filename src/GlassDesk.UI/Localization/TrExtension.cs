using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace GlassDesk.UI.Localization;

/// <summary>
/// XAML 中取界面文案的简写：<c>Text="{localization:Tr Settings.Appearance}"</c>。
/// </summary>
/// <remarks>
/// 直接派生自 <see cref="Binding"/>。XAML 解析器只对本身就是绑定
/// （<see cref="System.Windows.Data.BindingBase"/>）的标记扩展调用
/// <c>BindingOperations.SetBinding</c>；普通标记扩展的返回值一律被当作属性值交给
/// <c>SetValue</c>，于是把 <see cref="Binding"/> 返回给 <see cref="Window.Title"/> 这类属性会抛
/// <see cref="ArgumentException"/> 并让整个窗口加载失败，而返回
/// <see cref="DependencyProperty.UnsetValue"/> 之类又会覆盖掉扩展自己建立的绑定，
/// 让文案变成空白。让扩展本身就是绑定即可两条都避开。
/// 绑定指向 <see cref="TranslationSource.Instance"/> 的索引器，语言切换时由绑定系统自动刷新，
/// 界面不需要重建。只对已经提供英文表的键使用；未翻译的界面继续写字面量。
/// </remarks>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TrExtension : Binding
{
    /// <summary>供 XAML 以属性语法赋值时使用的无参构造函数。</summary>
    public TrExtension()
    {
    }

    /// <summary>按语义键创建扩展；<c>{localization:Tr Key}</c> 使用这个构造函数。</summary>
    /// <param name="key">语义键，与英文表中的键一致。</param>
    public TrExtension(string key)
    {
        Path = new PropertyPath($"[{key}]");
        Source = TranslationSource.Instance;
        Mode = BindingMode.OneWay;
    }
}
