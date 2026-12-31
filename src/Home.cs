using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Ostrovok;

static partial class Pages
{
    public const int Home = 13;
    /// <summary>Главная: песня с обложкой, рядом слова, ниже всё остальное.</summary>
    static (FrameworkElement, Action) HomePage()
    {
        var cover = new CoverBox(150, 18); var title = Ui.Text("", 19, null, true, true); title.MaxHeight = 52; var artist = Ui.Text("", 13.5, Ui.Dim); var a = Ui.Text("", 11, Ui.Dim); var b = Ui.Text("", 11, Ui.Dim); b.HorizontalAlignment = HorizontalAlignment.Right; var bar = new Bar(v => Media.Seek(v * Media.Duration));
        var play = Ui.IconBtn("\uE768", 18, Media.Toggle, Ui.Accent, Ui.Dark); var icon = (TextBlock)play.Child; var ctl = Ui.H(Ui.IconBtn("\uE892", 16, Media.Prev).Tip("Предыдущая"), play.At(12, 0, 12), Ui.IconBtn("\uE893", 16, Media.Next).Tip("Следующая")); var vol = new Bar(v => Volume.Value = v, true) { Value = Volume.Value, Width = 74 }; var vr = Ui.H(Ui.Icon("\uE767", 13, Ui.Dim).At(0, 0, 7), vol); vr.HorizontalAlignment = HorizontalAlignment.Right;
        var info = Ui.V(title, artist.At(0, 2, 0, 0)); info.VerticalAlignment = VerticalAlignment.Center; var left = Ui.V(Ui.Cols("auto *", cover, info.At(16)), bar.At(0, 12), Ui.Cols("* *", a, b), Ui.Cols("auto *", ctl, vr).At(0, 5)); left.VerticalAlignment = VerticalAlignment.Center;
        var time = Ui.Text("", 24, null, true); var date = Ui.Text("", 12, Ui.Dim); var wi = new WeatherIcon(24); var wt = Ui.Text("", 13); var top = Ui.Cols("auto * auto", time, date.At(10, 6), Ui.H(wi, wt.At(7))); var ly = new LyricsView(17); var words = new DockPanel(); DockPanel.SetDock(top, Dock.Top); words.Children.Add(top); words.Children.Add(ly.At(0, 10)); var box = Ui.Box(words, 16); box.Margin = new(20, 0, 0, 0); var upper = Ui.Cols("338 *", left, box); upper.Height = 268;
        var tiles = new UniformRows(8); var badges = new Dictionary<int, TextBlock>(); foreach (int i in Island.Order.Where(i => i != Home))
        {
            int n = i; var (name, glyph) = Island.TabOf(i); var ic = Ui.Icon(glyph, 21); ic.Height = 25; var t = Ui.Text(name, 11.5); t.HorizontalAlignment = HorizontalAlignment.Center; var badge = Ui.Text("", 10.5, Ui.Dark, true); badge.HorizontalAlignment = HorizontalAlignment.Center; var chip = new Border { Background = Ui.Accent, CornerRadius = new(8), MinWidth = 16, Height = 16, Padding = new(4, 0, 4, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 6, 8, 0), Child = badge, Visibility = Visibility.Collapsed }; badges[i] = badge;
            var g = new Grid(); var inner = Ui.V(ic, t.At(0, 5)); inner.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(inner); g.Children.Add(chip); var tile = new Border { CornerRadius = new(16), Background = Ui.Card, Margin = new(4), Cursor = Cursors.Hand, Child = g }; tile.MouseEnter += (_, _) => tile.Background = Ui.Hover; tile.MouseLeave += (_, _) => tile.Background = Ui.Card; tile.MouseLeftButtonUp += (_, e) => { e.Handled = true; Program.Island.Expand(n); }; tiles.Children.Add(tile);
        }
        tiles.Height = 196; tiles.Margin = new(-4, 14, -4, 0); int tick = 0; return (Ui.V(upper, tiles), () =>
        {
            cover.Update(); title.Text = Media.Has ? Media.Title : "Ничего не играет"; artist.Text = Media.Has ? Media.Artist : "Включите песню"; bar.Value = Media.Duration > 0 ? Media.Position / Media.Duration : 0; a.Text = Media.Has ? Ui.Time(Media.Position) : ""; b.Text = Media.Has ? Ui.Time(Media.Duration) : ""; icon.Text = Media.Playing ? "\uE769" : "\uE768"; ly.Update(); if (tick++ % 10 == 0) vol.Value = Volume.Value;
            var n = DateTime.Now; time.Text = n.ToString("HH:mm"); date.Text = n.ToString("dddd, d MMMM", Ui.Ru); wi.Visibility = Weather.Ok ? Visibility.Visible : Visibility.Collapsed; wi.Set(Weather.Code, Weather.IsDay); wt.Text = Weather.Ok ? Weather.T(Weather.Temp) : ""; int u = Friends.Unread; if (badges.TryGetValue(People, out var f)) { f.Text = u.ToString(); ((Border)f.Parent).Visibility = u > 0 ? Visibility.Visible : Visibility.Collapsed; }
        });
    }
}
/// <summary>Плитки одинакового размера: столько в ряд, сколько задано.</summary>
class UniformRows(int cols) : Panel
{
    int Rows => Math.Max(1, (Children.Count + cols - 1) / cols);
    protected override Size MeasureOverride(Size s) { foreach (UIElement c in Children) c.Measure(new(s.Width / cols, s.Height / Rows)); return new(s.Width, s.Height); }
    protected override Size ArrangeOverride(Size s) { double w = s.Width / cols, h = s.Height / Rows; for (int i = 0; i < Children.Count; i++) Children[i].Arrange(new(i % cols * w, i / cols * h, w, h)); return s; }
}
