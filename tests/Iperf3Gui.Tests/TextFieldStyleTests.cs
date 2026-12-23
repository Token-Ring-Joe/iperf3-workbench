using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Iperf3Gui.Core.Models;
using Iperf3Gui.ViewModels;

namespace Iperf3Gui.Tests;

/// <summary>Fokus- und Hover-Darstellung der Eingabefelder passend zum Theme.</summary>
public class TextFieldStyleTests
{
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void FocusedFieldsKeepFieldColor(bool dark)
    {
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready));
        using var _ = s;
        var vm = (MainViewModel)f.DataContext!;
        try
        {
            if (dark) vm.ThemeDark = true; else vm.ThemeLight = true;
            TestHelper.Render();

            var feld = f.HostInput;
            feld.Focus();
            var number = f.GetVisualDescendants().OfType<NumericUpDown>().First(n => n.IsEffectivelyVisible);
            // Zahlenfeld per Mausklick fokussieren wie im echten Einsatz
            var zahl2 = f.GetVisualDescendants().OfType<NumericUpDown>().Where(n => n.IsEffectivelyVisible).Skip(1).First();
            var p2 = zahl2.TranslatePoint(new Point(zahl2.Bounds.Width / 2, zahl2.Bounds.Height / 2), f)!.Value;
            f.MouseDown(p2, MouseButton.Left);
            f.MouseUp(p2, MouseButton.Left);
            TestHelper.Render();
            // Rahmen des inneren Textfelds muss vollständig im (geclippten) Zahlenfeld liegen
            var innen = zahl2.GetVisualDescendants().OfType<TextBox>().Single();
            Assert.True(innen.IsFocused, "Zahlenfeld nicht fokussiert");
            Assert.Equal(new Rect(zahl2.Bounds.Size), innen.Bounds);
            using (var b2 = f.CaptureRenderedFrame()!)
                Screenshot.Save(b2, dark ? "number-fokus-dark.png" : "number-fokus-light.png");
            feld.Focus();
            var mitte = number.TranslatePoint(new Point(number.Bounds.Width / 2, number.Bounds.Height / 2), f)!.Value;
            f.MouseMove(mitte, RawInputModifiers.None);
            TestHelper.Render();

            using var bild = f.CaptureRenderedFrame()!;
            Screenshot.Save(bild, dark ? "textfelder-dark.png" : "textfelder-light.png");

            var erwartet = ((ISolidColorBrush)f.FindResource(f.ActualThemeVariant, "FieldColor")!).Color;
            foreach (var box in new Control[] { feld, number }.SelectMany(c => c.GetVisualDescendants().OfType<TextBox>().Prepend(c as TextBox)).OfType<TextBox>())
            {
                var rahmen = box.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PART_BorderElement");
                Assert.Equal(erwartet, ((ISolidColorBrush)rahmen.Background!).Color);
                Assert.Equal(box.CornerRadius, rahmen.CornerRadius);
            }
        }
        finally
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        }
    }

    private static readonly IperfStatus Ready = new(IperfState.Ready, "/usr/local/bin/iperf3", new IperfVersion(3, 22, 1));
}
