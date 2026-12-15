using System.Globalization;
using System.Windows;
using System.Windows.Markup;

namespace EtripAnalyzer;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Make WPF bindings format numbers and dates with the user's regional settings, not en-US.
        var language = XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag);
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(language));
        // Runs and Hyperlinks are content elements, which do not inherit the override above.
        FrameworkContentElement.LanguageProperty.OverrideMetadata(typeof(System.Windows.Documents.TextElement), new FrameworkPropertyMetadata(language));
        base.OnStartup(e);
    }
}
