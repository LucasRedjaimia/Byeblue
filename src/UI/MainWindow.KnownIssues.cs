using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using WinCrashDoctor.Detection;

namespace WinCrashDoctor
{
    /// <summary>
    /// Fixes page, second part: documented problems of precise hardware (data/known-issues.json). Their fix is a BIOS,
    /// firmware or driver version, so the card explains and opens the maker's page instead of applying anything.
    /// </summary>
    public partial class MainWindow
    {
        /// <summary>The issues the two filters let through (group pills and "my hardware only").</summary>
        private List<IssueResult> VisibleIssues(bool myHardwareOnly)
        {
            if (_lastResult == null || _lastResult.KnownIssues == null) return new List<IssueResult>();
            return _lastResult.KnownIssues
                .Where(r => _fixGroupFilter == FixGroup.All || r.Issue.Group == _fixGroupFilter)
                .Where(r => !myHardwareOnly || r.State != IssueState.NotConcerned)
                .ToList();
        }

        /// <summary>One titled list of issue cards (nothing when the list is empty).</summary>
        private void AddIssueSection(string titleKey, string subKey, List<IssueResult> issues)
        {
            if (issues.Count == 0) return;
            _fixesListPanel.Children.Add(ResFg(new TextBlock
            {
                Text = Localizer.S(titleKey) + " (" + issues.Count + ")",
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, _fixesListPanel.Children.Count > 0 ? 18 : 0, 0, 2),
                TextWrapping = TextWrapping.Wrap
            }, "TextPrimary"));
            _fixesListPanel.Children.Add(ResFg(new TextBlock
            {
                Text = Localizer.S(subKey),
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 8),
                TextWrapping = TextWrapping.Wrap
            }, "TextSecondary"));
            foreach (IssueResult r in issues) _fixesListPanel.Children.Add(BuildIssueCard(r));
        }

        internal static string IssueStateText(IssueState s)
        {
            switch (s)
            {
                case IssueState.Affected: return Localizer.S("known_issues.state_affected");
                case IssueState.ToCheck: return Localizer.S("known_issues.state_check");
                case IssueState.Fixed: return Localizer.S("known_issues.state_fixed");
                default: return Localizer.S("known_issues.state_other");
            }
        }

        private static string IssueActionText(string action)
        {
            switch (action)
            {
                case "bios": return Localizer.S("known_issues.action_bios");
                case "firmware": return Localizer.S("known_issues.action_firmware");
                case "driver": return Localizer.S("known_issues.action_driver");
                case "setting": return Localizer.S("known_issues.action_setting");
                case "replacement": return Localizer.S("known_issues.action_replacement");
                default: return Localizer.S("known_issues.action_software");
            }
        }

        private Border BuildIssueCard(IssueResult r)
        {
            KnownIssue issue = r.Issue;
            Border card = ResBorder(ResBg(new Border
            {
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(18, 14, 14, 14),
                Margin = new Thickness(0, 0, 0, 4)
            }, "BgCard"), "BorderCard");

            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = new StackPanel { Margin = new Thickness(0, 0, 18, 0), VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(ResFg(new TextBlock { Text = issue.Title, FontSize = 14, TextWrapping = TextWrapping.Wrap }, "TextPrimary"));
            left.Children.Add(ResFg(new TextBlock { Text = issue.What, FontSize = 12, Margin = new Thickness(0, 2, 0, 4), TextWrapping = TextWrapping.Wrap }, "TextSecondary"));

            TextBlock fix = ResFg(new TextBlock { FontSize = 12, Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap }, "TextPrimary");
            fix.Inlines.Add(new Run(IssueActionText(issue.action) + Localizer.S("known_issues.colon")) { FontWeight = FontWeights.SemiBold });
            fix.Inlines.Add(new Run(issue.Fix));
            if (r.State != IssueState.Fixed) left.Children.Add(fix); // nothing left to do

            // State, hardware concerned, then the versions compared
            TextBlock meta = ResFg(new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap }, "TextMuted");
            var state = new Run(IssueStateText(r.State));
            state.SetResourceReference(TextElement.ForegroundProperty,
                r.State == IssueState.Affected ? "WarnFg" : r.State == IssueState.Fixed ? "SuccessFg" : "TextMuted");
            meta.Inlines.Add(state);
            meta.Inlines.Add(new Run("  ·  " + issue.scope));
            if (issue.evidence == "community") meta.Inlines.Add(new Run("  ·  " + Localizer.S("known_issues.evidence_community")));
            left.Children.Add(meta);

            var versions = new List<string>();
            if (!string.IsNullOrEmpty(r.Found)) versions.Add(Localizer.F("known_issues.on_this_pc", r.Found));
            if (!string.IsNullOrEmpty(r.FixedIn)) versions.Add(Localizer.F("known_issues.fixed_in", r.FixedIn));
            if (versions.Count > 0)
                left.Children.Add(ResFg(new TextBlock { Text = string.Join("  ·  ", versions), FontSize = 12, Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap }, "TextMuted"));

            Grid.SetColumn(left, 0);
            row.Children.Add(left);

            Button open = CreateFlatButton(Localizer.S("known_issues.open_page"), "BgCard", "TextPrimary", "BorderCard", new Thickness(13, 6, 13, 6), 12.2);
            open.MinWidth = 118;
            open.VerticalAlignment = VerticalAlignment.Center;
            open.ToolTip = r.Url;
            open.Click += (s, e) => ExecuteQuickAction(null, r.Url);
            Grid.SetColumn(open, 1);
            row.Children.Add(open);

            card.Child = row;
            return card;
        }
    }
}
