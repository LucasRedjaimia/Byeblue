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

        /// <summary>The issues in one state, as a closed group (nothing when there is none).</summary>
        private void AddIssueGroup(Panel host, string titleKey, string subKey, List<IssueResult> issues, IssueState state)
        {
            AddFoldGroup(host, "group:" + state, Localizer.S(titleKey), Localizer.S(subKey),
                issues.Where(r => r.State == state).Select(r => BuildIssueCard(r, false)).ToList());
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

        private ClickableCard BuildIssueCard(IssueResult r, bool open)
        {
            KnownIssue issue = r.Issue;
            var body = new StackPanel();
            body.Children.Add(FoldText(issue.What, "TextSecondary", 0));
            if (r.State != IssueState.Fixed) // nothing left to do
            {
                TextBlock fix = FoldText("", "TextPrimary", 6);
                fix.Inlines.Add(new Run(IssueActionText(issue.action) + Localizer.S("known_issues.colon")) { FontWeight = FontWeights.SemiBold });
                fix.Inlines.Add(new Run(issue.Fix));
                body.Children.Add(fix);
            }

            // Hardware concerned, then the versions compared
            body.Children.Add(FoldText(issue.scope + (issue.evidence == "community" ? "  ·  " + Localizer.S("known_issues.evidence_community") : ""), "TextMuted", 8));
            var versions = new List<string>();
            if (!string.IsNullOrEmpty(r.Found)) versions.Add(Localizer.F("known_issues.on_this_pc", r.Found));
            if (!string.IsNullOrEmpty(r.FixedIn)) versions.Add(Localizer.F("known_issues.fixed_in", r.FixedIn));
            if (versions.Count > 0) body.Children.Add(FoldText(string.Join("  ·  ", versions), "TextMuted", 0));

            Button page = CreateFlatButton(Localizer.S("known_issues.open_page"), "BgCard", "TextPrimary", "BorderCard", new Thickness(13, 6, 13, 6), 12.2);
            page.ToolTip = r.Url;
            page.Click += (s, e) => ExecuteQuickAction(null, r.Url);
            var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            AddFoldButton(buttons, page);
            body.Children.Add(buttons);

            // In a group, the state is already in its title.
            bool affected = r.State == IssueState.Affected;
            return FoldCard("issue:" + issue.id, open, issue.Title, null, affected ? IssueStateText(r.State) : null, "WarnFg", null, body);
        }
    }
}
