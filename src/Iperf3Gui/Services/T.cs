using Avalonia.Data;

namespace Iperf3Gui.Services;

/// <summary>
/// Kurzschreibweise für übersetzte Texte in XAML: <c>Text="{l:T Durchsatz}"</c>.
/// Liefert eine Bindung an <see cref="Localization"/>, damit ein Sprachwechsel sofort wirkt.
/// </summary>
public sealed class T(string key)
{
    public string Key { get; set; } = key;

    public object ProvideValue(IServiceProvider _) => new ReflectionBinding($"[{Key}]")
    {
        Source = Localization.Instance,
        Mode = BindingMode.OneWay,
    };
}
