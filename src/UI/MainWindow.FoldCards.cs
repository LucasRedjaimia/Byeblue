using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WinCrashDoctor
{
    /// <summary>
    /// Cards of Fixes and Hardware: one line (title, state), the text on click. What needs no action is further down,
    /// or in a closed group.
    /// </summary>
    public partial class MainWindow
    {
        /// <summary>Cards and groups the user opened or closed: a new scan or another filter leaves them as they were.</summary>
        private readonly Dictionary<string, bool> _foldOpen = new Dictionary<string, bool>();

        /// <param name="key">Remembers whether the user opened it.</param>
        /// <param name="open">Open until the user says otherwise.</param>
        /// <param name="sub">Second line, or null.</param>
        /// <param name="action">Button that stays visible when the card is closed, or null.</param>
        private ClickableCard FoldCard(string key, bool open, string title, string sub, string state, string stateFg, UIElement action, UIElement content)
        {
            ClickableCard card = FoldShell(title);
            Grid row = FoldRow(title, sub, 14);
            if (!string.IsNullOrEmpty(state))
            {
                TextBlock st = ResFg(new TextBlock { Text = state, FontSize = 12, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }, stateFg);
                Grid.SetColumn(st, 1);
                row.Children.Add(st);
                AutomationProperties.SetName(card, title + ", " + state);
            }
            if (action != null)
            {
                Grid.SetColumn(action, 2);
                row.Children.Add(action);
            }
            // The text is for reading: a click on it does not close the card.
            var body = new Border { Margin = new Thickness(0, 8, 0, 2), Child = content, Background = Brushes.Transparent, Cursor = Cursors.Arrow };
            body.MouseLeftButtonUp += (s, e) => e.Handled = true;
            var stack = new StackPanel();
            stack.Children.Add(row);
            stack.Children.Add(body);
            card.Child = stack;
            WireFold(card, row, body, key, open);
            return card;
        }

        /// <summary>A line with a count that opens a list of cards, added to <paramref name="host"/>; null when there is none.</summary>
        private ClickableCard AddFoldGroup(Panel host, string key, string title, string sub, IList<ClickableCard> cards)
        {
            if (cards.Count == 0) return null;
            string text = title + " (" + cards.Count + ")";
            ClickableCard header = FoldShell(text);
            Grid row = FoldRow(text, null, 14);
            header.Child = row;

            // Beside the header, not inside it: a click on one of these cards must not close the group.
            var list = new StackPanel { Margin = new Thickness(14, 0, 0, 0) };
            if (!string.IsNullOrEmpty(sub))
                list.Children.Add(ResFg(new TextBlock { Text = sub, FontSize = 12, Margin = new Thickness(0, 4, 0, 8), TextWrapping = TextWrapping.Wrap }, "TextSecondary"));
            foreach (ClickableCard c in cards) list.Children.Add(c);
            var body = new Border { Margin = new Thickness(0, 0, 0, 10), Child = list };
            WireFold(header, row, body, key, false);
            host.Children.Add(header);
            host.Children.Add(body);
            return header;
        }

        private void AddFoldHeading(Panel host, string text)
        {
            host.Children.Add(ResFg(new TextBlock
            {
                Text = text,
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, host.Children.Count > 0 ? 18 : 0, 0, 8),
                TextWrapping = TextWrapping.Wrap
            }, "TextPrimary"));
        }

        private ClickableCard FoldShell(string name)
        {
            ClickableCard card = ResBorder(ResBg(new ClickableCard
            {
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(18, 11, 14, 11),
                Margin = new Thickness(0, 0, 0, 4)
            }, "BgCard"), "BorderCard");
            AutomationProperties.SetName(card, name);
            return card;
        }

        /// <summary>Title, then free columns for the state and a button; <see cref="WireFold"/> adds the chevron.</summary>
        private static Grid FoldRow(string title, string sub, double size)
        {
            var row = new Grid { MinHeight = 22 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int i = 0; i < 2; i++) row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            var heads = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            heads.Children.Add(ResFg(new TextBlock { Text = title, FontSize = size, TextWrapping = TextWrapping.Wrap }, "TextPrimary"));
            if (!string.IsNullOrEmpty(sub))
                heads.Children.Add(ResFg(new TextBlock { Text = sub, FontSize = 12, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap }, "TextSecondary"));
            row.Children.Add(heads);
            return row;
        }

        private void WireFold(ClickableCard card, Grid row, Border body, string key, bool open)
        {
            bool chosen;
            if (_foldOpen.TryGetValue(key, out chosen)) open = chosen;
            TextBlock chevron = Chevron(open);
            chevron.HorizontalAlignment = HorizontalAlignment.Right;
            chevron.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(chevron, 3);
            row.Children.Add(chevron);
            body.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            card.Expanded = open;
            card.Activated += () =>
            {
                bool show = card.Expanded != true;
                Motion.Expand(body, show);
                Motion.Turn(chevron, show ? 180 : 0);
                card.Expanded = show;
                _foldOpen[key] = show;
            };
            card.OpenNow = () =>
            {
                if (card.Expanded == true) return;
                body.Visibility = Visibility.Visible;
                Motion.Turn(chevron, 180);
                card.Expanded = true;
                _foldOpen[key] = true;
            };
        }

        private static TextBlock FoldText(string text, string fg, double top)
        {
            return ResFg(new TextBlock { Text = text, FontSize = 12, LineHeight = 18, Margin = new Thickness(0, top, 0, 0), TextWrapping = TextWrapping.Wrap }, fg);
        }
    }
}
