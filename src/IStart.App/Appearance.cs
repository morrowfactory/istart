using System.Windows;
using System.Windows.Media;

namespace IStart;

internal static class Appearance
{
    internal static void Apply(string theme)
    {
        var windows = theme == "Windows";
        var resources = Application.Current.Resources;
        void Brush(string key, string value)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
            brush.Freeze();
            resources[key] = brush;
        }
        Brush("Surface", windows ? "#EFF5FD" : "#F1F4FC");
        var background = new LinearGradientBrush(
            windows ? Color.FromRgb(225, 238, 254) : Color.FromRgb(234, 241, 255),
            windows ? Color.FromRgb(246, 245, 253) : Color.FromRgb(245, 241, 253), 32);
        background.Freeze();
        resources["MenuBackground"] = background;
        Brush("ContentSurface", windows ? "#DFFFFFFF" : "#FFFFFF");
        Brush("TextPrimary", windows ? "#18283D" : "#202124");
        Brush("TextSecondary", windows ? "#485D74" : "#4A5264");
        Brush("TextMuted", windows ? "#5C6B80" : "#646A7A");
        Brush("Accent", windows ? "#0067BE" : "#1551B8");
        Brush("AccentSoft", windows ? "#E1EDFD" : "#E2ECFF");
        Brush("ButtonSurface", windows ? "#FFFFFF" : "#E9F0FF");
        Brush("ButtonOutline", windows ? "#DDE3EB" : "#00000000");
        Brush("Outline", windows ? "#DDE3EB" : "#DADCE0");
        Brush("HoverSurface", windows ? "#EBF2FC" : "#EFF3FD");
        Brush("ActionHover", windows ? "#BFFFFFFF" : "#DCE6FD");
        Brush("ButtonText", windows ? "#1B1F24" : "#0B57D0");
        Brush("SelectionText", windows ? "#1B1F24" : "#0B57D0");
        Brush("InputFocusOutline", windows ? "#BBCDE5" : "#5D83DA");
        Brush("StatusSurface", windows ? "#F8FBFF" : "#FFFFFF");
        Brush("SearchSurface", "#FFFFFF");
        Brush("FooterSurface", windows ? "#70F8FBFF" : "#00000000");
        Brush("NavigationSelection", windows ? "#8CFFFFFF" : "#D1E3FF");
        Brush("AddActionSurface", windows ? "#0067BE" : "#D6E6FF");
        Brush("AddActionText", windows ? "#FFFFFF" : "#0A418C");
        Brush("AccountSurface", windows ? "#D5E6FB" : "#D8E5FF");
        Brush("AccountText", windows ? "#175A99" : "#1755B8");
        Brush("Divider", windows ? "#D5E0ED" : "#D5DAE9");
        Brush("TileSurface", windows ? "#00000000" : "#F2F5FB");
        Brush("CardOutline", windows ? "#C7D7E9" : "#00000000");
        Brush("CountSurface", windows ? "#E5F0FF" : "#EDF1FA");
        resources["ButtonRadius"] = new CornerRadius(windows ? 4 : 20);
        resources["ActionRadius"] = new CornerRadius(windows ? 6 : 20);
        resources["NavigationRadius"] = new CornerRadius(windows ? 6 : 24);
        resources["InputRadius"] = new CornerRadius(windows ? 4 : 22);
        resources["ItemRadius"] = new CornerRadius(windows ? 7 : 16);
        resources["CardRadius"] = new CornerRadius(windows ? 10 : 24);
        resources["HeaderMargin"] = windows ? new Thickness(20, 5, 16, 0) : new Thickness(20, 0, 14, 0);
        resources["ContentMargin"] = windows ? new Thickness(16, 6, 16, 0) : new Thickness(0, 0, 16, 0);
        resources["NavigationMargin"] = windows ? new Thickness(16, 0, 16, 0) : new Thickness(12, 8, 12, 0);
        resources["StatusMargin"] = new Thickness(16, 4, 16, 0);
        resources["FooterPadding"] = new Thickness(18, 0, 18, 0);
        resources["ContentPadding"] = windows ? new Thickness(14, 8, 14, 8) : new Thickness(14, 12, 14, 10);
        resources["HeaderHeight"] = new GridLength(windows ? 62 : 74);
        resources["SearchHeight"] = windows ? 38.0 : 44.0;
        resources["ActionSize"] = windows ? 32.0 : 36.0;
        resources["HeaderActionSize"] = windows ? 36.0 : 40.0;
        resources["NavigationHeight"] = windows ? 34.0 : 44.0;
        resources["NavigationPadding"] = new Thickness(windows ? 1 : 14, 0, windows ? 1 : 10, 0);
        resources["SectionSize"] = windows ? 16.0 : 18.0;
        resources["TileIconSize"] = windows ? 32.0 : 30.0;
        resources["AppColumns"] = windows ? 6 : 5;
        resources["NavigationAlignment"] = windows ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        resources["ButtonPadding"] = new Thickness(12, windows ? 6 : 7, 12, windows ? 6 : 7);
        resources["TileHeight"] = windows ? 72.0 : 66.0;
        resources["MenuFont"] = new FontFamily(windows ? "Segoe UI Variable, Microsoft YaHei UI" : "Segoe UI, Microsoft YaHei UI");
        resources["SelectionIndicatorVisibility"] = windows ? Visibility.Visible : Visibility.Collapsed;
        resources["WindowsBrandVisibility"] = windows ? Visibility.Visible : Visibility.Collapsed;
        resources["GoogleBrandVisibility"] = windows ? Visibility.Collapsed : Visibility.Visible;
    }
}
