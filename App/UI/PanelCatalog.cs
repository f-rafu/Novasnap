using System.Windows;
using System.Windows.Controls;
using Novasnap.Model;
using Novasnap.Sys;

namespace Novasnap.UI
{
    /// <summary>上部メニューと簡易パネルの項目の、名前とアイコン</summary>
    internal static class PanelCatalog
    {
        /// <summary>quick は簡易パネルの項目（同じ名前でも意味が少し違う）</summary>
        public static string Label(string id, bool quick)
        {
            if (ToastActions.CommandId(id) is { } command)
                return App.Settings.Command(command) is { } c ? CommandRunner.NameOf(c) : Loc.T("command.unnamed");
            return id switch
            {
                BarActions.Snap => Loc.T("bar.snap"),
                BarActions.Pin => Loc.T(quick ? "quick.pin" : "bar.pin"),
                BarActions.Hide => Loc.T("bar.hide"),
                QuickActions.EditFile => Loc.T("quick.editFile"),
                QuickActions.PinFile => Loc.T("quick.pinFile"),
                BarActions.Clip => Loc.T(quick ? "quick.clip" : "bar.clip"),
                BarActions.Folder => Loc.T("bar.folder"),
                BarActions.Settings => Loc.T("bar.settings"),
                _ => Loc.T("mode." + id),
            };
        }

        public static FrameworkElement Icon(string id, double size)
        {
            if (ToastActions.CommandId(id) is { } command)
            {
                var program = App.Settings.Command(command)?.Program ?? "";
                return ProgramIcon.Of(program) is { } image
                    ? new Image { Source = image, Width = size, Height = size }
                    : Glyphs.Make(Glyphs.Command, size, stroke: 1.6);
            }
            var data = id switch
            {
                BarActions.Snap => Glyphs.Snap,
                BarActions.Pin => Glyphs.Pin,
                BarActions.Hide => Glyphs.Hide,
                QuickActions.EditFile => Glyphs.Pen,
                QuickActions.PinFile => Glyphs.Picture,
                BarActions.Clip => Glyphs.Clipboard,
                BarActions.Folder => Glyphs.Folder,
                BarActions.Settings => Glyphs.Settings,
                _ => Glyphs.OfMode(id),
            };
            return Glyphs.Make(data, size, stroke: 1.6);
        }

        /// <summary>上にアイコン、下に名前を置いた中身</summary>
        public static StackPanel Tile(string id, bool quick, double iconSize = 18)
        {
            var icon = Icon(id, iconSize);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            var panel = new StackPanel();
            panel.Children.Add(icon);
            panel.Children.Add(new TextBlock
            {
                Text = Label(id, quick), FontSize = 10.5, Margin = new Thickness(0, 4, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center,
            });
            return panel;
        }
    }
}
