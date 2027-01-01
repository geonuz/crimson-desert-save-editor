using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;

namespace CDSE.App;

public sealed partial class ActionGlyph : FrameworkElement
{
    public static readonly DependencyProperty ShowProperty = DependencyProperty.RegisterAttached("Show", typeof(bool), typeof(ActionGlyph), new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.Inherits));
    public static void SetShow(DependencyObject target, bool value) => target.SetValue(ShowProperty, value);
    public static bool GetShow(DependencyObject target) => (bool)target.GetValue(ShowProperty);
    // What comes after a bar is filled.
    private static readonly Dictionary<string, Geometry[]> paths = JsonSerializer.Deserialize<Dictionary<string, string>>(
        File.ReadAllBytes(Path.Combine(CatalogFiles.Resources, "data/ui_icons.json")))!
        .ToDictionary(p => p.Key, p => p.Value.Split('|').Select(part => { var geometry = Geometry.Parse(part); geometry.Freeze(); return geometry; }).ToArray());
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(string), typeof(ActionGlyph), new FrameworkPropertyMetadata("apply", FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(ActionGlyph), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));
    public string Kind { get => (string)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    protected override void OnRender(DrawingContext dc)
    {
        if (!paths.TryGetValue(Kind ?? "", out var parts)) return;
        dc.PushTransform(new ScaleTransform(ActualWidth / 24, ActualHeight / 24));
        var pen = new Pen(Foreground, 1.7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        for (int i = 0; i < parts.Length; i++) dc.DrawGeometry(i == 0 ? null : Foreground, pen, parts[i]);
        dc.Pop();
    }
    public static IValueConverter Converter { get; } = new LabelConverter();
    private sealed partial class LabelConverter : IValueConverter
    {
        [GeneratedRegex(@" \([\d.,\s]+\)$")]
        private static partial Regex TrailingCount();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string text = Tr.EnglishCaption(TrailingCount().Replace(value as string ?? "", "")).ToLowerInvariant();
            if (text.Length <= 1) return "";
            foreach (var (kind, words) in new (string, string[])[] {
                ("outfit", ["try on a set"]), ("swap", ["try on"]), ("character", ["in 3d"]), ("apply", ["to the save"]),
                ("update", ["update","업데이트"]), ("delete", ["delete","remove","삭제","제거"]), ("save", ["save","저장","백업"]),
                ("open", ["open","browse","folder","열기","찾아보기","폴더","슬롯 선택"]),
                ("redo", ["redo"]), ("undo", ["undo","cancel","취소","되돌리기"]), ("backup", ["history"]), ("swap", ["swap","replace","교체","교환"]),
                ("refresh", ["load","refresh","sync","불러오기","새로고침","동기화"]), ("help", ["help","도움말"]),
                ("settings", ["settings","설정"]), ("next", ["next","다음"]), ("previous", ["previous","이전"]) })
                if (words.Any(text.Contains)) return kind;
            foreach (string kind in new[] { "add", "export", "import", "up", "down", "rename", "rotate" })
                if (Regex.IsMatch(text, $@"\b{kind}\b")) return kind;
            return "apply";
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
