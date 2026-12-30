// ====================================================
//
// > Solution: Pardeh
//
// > Project: Pardeh.UI
//
// > FileName: EmbeddedLyricsDialog.cs
//
// ====================================================

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Pardeh.Core.Changes;

namespace Pardeh.UI.Rendering;

/// <summary>Edits each discovered embedded lyrics field separately; removing one never implies removing its siblings.</summary>
internal static class EmbeddedLyricsDialog
{
    public static async Task<TagLyricsField[]?> Ask(Window owner, IReadOnlyList<TagLyricsField> fields)
    {
        var entries = fields.Select(field =>
        {
            var title = new TextBlock
            {
                Text = Label(field),
                FontFamily = UiTheme.Family,
                FontWeight = FontWeight.SemiBold,
                Foreground = Brushes.Black
            };
            var editor = new TextBox
            {
                Text = field.Value,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                MinHeight = 96,
                MaxHeight = 170
            };
            var remove = new CheckBox
            {
                Content = "Remove this field only",
                FontFamily = UiTheme.Family,
                Foreground = Brushes.Black
            };
            var panel = new StackPanel
            {
                Spacing = 6,
                Children =
                {
                    title,
                    editor,
                    remove,
                    new Border { Height = 1, Background = new SolidColorBrush(Color.Parse("#D6DCE5")) }
                }
            };
            return (field, editor, remove, panel);
        }).ToArray();

        var content = new StackPanel
        {
            Margin = new Thickness(14),
            Spacing = 10,
            Children =
            {
                new TextBlock
                {
                    Text = "Each entry is a separate field stored inside the audio file. Synchronized timestamps are kept when editing SYLT or LRC content. Use the checkbox to remove a field; leaving its editor blank will keep the original value.",
                    TextWrapping = TextWrapping.Wrap,
                    FontFamily = UiTheme.Family,
                    Foreground = Brushes.Black
                },
                new ScrollViewer
                {
                    MaxHeight = 470,
                    Content = new StackPanel { Spacing = 12, Children = { } }
                }
            }
        };
        var list = (StackPanel)((ScrollViewer)content.Children[1]).Content!;
        foreach (var entry in entries)
            list.Children.Add(entry.panel);

        if (fields.Count == 0)
            list.Children.Add(new TextBlock
            {
                Text = "No supported embedded lyrics fields were found in this file.",
                FontFamily = UiTheme.Family,
                Foreground = Brushes.Black
            });

        TagLyricsField[]? result = null;
        var error = new TextBlock
        {
            Foreground = Brushes.DarkRed,
            FontFamily = UiTheme.Family,
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false
        };
        var ok = new Button
        {
            Content = "Save fields",
            Width = 100,
            IsDefault = true,
            IsEnabled = fields.Count > 0,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        var cancel = new Button
        {
            Content = "Cancel",
            Width = 80,
            IsCancel = true,
            HorizontalContentAlignment = HorizontalAlignment.Center
        };
        var dialog = new Window
        {
            Title = "Edit embedded lyrics",
            Width = 620,
            Height = 640,
            MinWidth = 440,
            MinHeight = 360,
            CanResize = true,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(8),
                Spacing = 8,
                Children =
                {
                    content,
                    error,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 8,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Children = { ok, cancel }
                    }
                }
            }
        };

        ok.Click += (_, _) =>
        {
            result = entries.Select(entry => entry.field with
            {
                Value = entry.remove.IsChecked == true || string.IsNullOrEmpty(entry.editor.Text)
                    ? entry.remove.IsChecked == true ? string.Empty : entry.field.Value
                    : entry.editor.Text
            }).ToArray();
            dialog.Close();
        };
        cancel.Click += (_, _) => dialog.Close();
        UiTheme.Dialog(dialog);
        await dialog.ShowDialog(owner);
        return result;
    }

    private static string Label(TagLyricsField field)
    {
        var id = field.Id;
        if (id.StartsWith("id3v2:SYLT:", StringComparison.Ordinal))
            return "ID3v2 · SYLT · synchronized lyrics";
        if (id.StartsWith("id3v2:USLT:", StringComparison.Ordinal))
            return "ID3v2 · USLT · " + id["id3v2:USLT:".Length..];
        if (id.StartsWith("id3v2:TXXX:", StringComparison.Ordinal))
            return "ID3v2 · custom text · " + id["id3v2:TXXX:".Length..];
        if (id.StartsWith("xiph:", StringComparison.Ordinal))
            return "Vorbis / FLAC · " + id["xiph:".Length..];
        return "Container lyrics · " + id;
    }
}
