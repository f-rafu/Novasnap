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
                QuickActions.Capture => Loc.T("quick.capture"),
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
                QuickActions.Capture => Glyphs.Camera,
                QuickActions.EditFile => Glyphs.Pen,
                QuickActions.PinFile => Glyphs.Picture,
                BarActions.Clip => Glyphs.Clipboard,
                BarActions.Folder => Glyphs.Folder,
                BarActions.Settings => Glyphs.Settings,
                _ => Glyphs.OfMode(id),
            };
            return Glyphs.Make(data, size, stroke: 1.6);
        }

        /// <summary>囲んだ後のメニューの項目の名前</summary>
        public static string SelectLabel(string id) => Loc.T("select." + id);

        public static string SelectGlyph(string id) => id switch
        {
            SelectActions.Edit => Glyphs.Pen,
            SelectActions.Pin => Glyphs.Pin,
            SelectActions.Copy => Glyphs.Copy,
            _ => Glyphs.Save,
        };

        public static StackPanel SelectTile(string id) => Tile(Glyphs.Make(SelectGlyph(id), 18, stroke: 1.6), SelectLabel(id));

        /// <summary>通知のボタンの名前（通知に出る文字と同じ）</summary>
        public static string ToastLabel(string id) =>
            App.Settings.Command(ToastActions.CommandId(id)) is { } command ? CommandRunner.NameOf(command) : Loc.T(id switch
            {
                ToastActions.Folder => "toast.folder",
                ToastActions.Edit => "toast.edit",
                ToastActions.Open => "toast.open",
                ToastActions.Copy => "toast.copy",
                ToastActions.CopyPath => "toast.copyPath",
                ToastActions.Pin => "toast.pin",
                ToastActions.Ocr => "toast.ocr",
                ToastActions.Delete => "toast.delete",
                _ => "toast.close",
            });

        /// <summary>通知のボタンの、アイコンと名前を置いた中身</summary>
        public static StackPanel ToastTile(string id)
        {
            var data = id switch
            {
                ToastActions.Close => Glyphs.Close,
                ToastActions.Folder => Glyphs.Folder,
                ToastActions.Edit => Glyphs.Pen,
                ToastActions.Open => Glyphs.Open,
                ToastActions.Copy => Glyphs.Copy,
                ToastActions.CopyPath => Glyphs.CopyPath,
                ToastActions.Pin => Glyphs.Pin,
                ToastActions.Ocr => Glyphs.Ocr,
                ToastActions.Delete => Glyphs.Trash,
                _ => null,
            };
            return Tile(data == null ? Icon(id, 18) : Glyphs.Make(data, 18, stroke: 1.6), ToastLabel(id));
        }

        /// <summary>上にアイコン、下に名前を置いた中身</summary>
        public static StackPanel Tile(string id, bool quick, double iconSize = 18) => Tile(Icon(id, iconSize), Label(id, quick));

        private static StackPanel Tile(FrameworkElement icon, string label)
        {
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            var panel = new StackPanel();
            panel.Children.Add(icon);
            panel.Children.Add(new TextBlock
            {
                Text = label, FontSize = 10.5, Margin = new Thickness(0, 4, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center,
            });
            return panel;
        }
    }
}
