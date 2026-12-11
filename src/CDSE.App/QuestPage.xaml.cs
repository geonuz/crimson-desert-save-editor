using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CDSE.Core.Saves;

namespace CDSE.App;

public partial class QuestNode(string identity, string name, uint? quest, uint[] quests, QuestNode[] children) : ObservableObject
{
    public string Identity { get; } = identity;
    public string Name { get; } = name;
    public uint? Quest { get; } = quest;
    public uint[] Quests { get; } = quests;
    public QuestNode[] Children { get; } = children;
    // Bound both ways to the tree item, so the page can open and select a node the tree has not drawn yet.
    [ObservableProperty] private bool expanded;
    [ObservableProperty] private bool selected;
    [ObservableProperty] private string count = "";
    [ObservableProperty] private string status = "";
    [ObservableProperty] private bool done;
}
/// <summary>A mission, or one of its checkpoints (<see cref="IsChild"/>) indented under it. Dim: not started yet.</summary>
public sealed record QuestRow(uint Key, string Role, string Name, string InternalName, string Status, string Stages, bool Done, bool IsChild = false, bool Dim = false)
{
    public string DisplayName => IsChild ? "   └  " + Name : Name;
}
/// <summary>A quest in the list a chapter, region or faction shows.</summary>
public sealed record QuestGroupRow(uint Key, string Name, string InternalName, string Progress, string Status, bool Done, bool Dim);

/// <summary>The main quest journal (<see cref="Kind"/> "main", by chapter) or the faction quests ("faction", by region and faction),
/// with last-resort checkpoint recovery for a quest stuck in progress.</summary>
public partial class QuestPage : UserControl
{
    private static QuestCatalog Catalog => QuestCatalog.Shared;
    private static bool Visible(uint quest) => !DlcContent.Hidden || !DlcContent.Shared.Quests.Contains(quest);
    private MainViewModel Model => (MainViewModel)DataContext;
    private QuestJournalState? Journal => Model.QuestJournal;
    public string Kind { get; set; } = "main";
    private bool Main => Kind == "main";
    private uint[] AllQuests => Catalog.Quests.Values.Where(q => q.IsMain == Main && Visible(q.Key)).Select(q => q.Key).ToArray();
    private QuestNode[] nodes = [];
    private QuestNode? selected;
    private bool updating;
    public QuestPage()
    {
        InitializeComponent();
        Loaded += (_, _) => Header.HelpTopic = Main ? "quest.main_title" : "quest.faction_title";
        Ui.Follow(this, nameof(MainViewModel.QuestJournal), Populate);
        Ui.Follow(this, nameof(MainViewModel.QuestRecoveryUnlocked), UpdateActions, Populate);
    }
    private static IEnumerable<QuestNode> All(IEnumerable<QuestNode> source) => source.SelectMany(n => new[] { n }.Concat(All(n.Children)));
    private bool Done(uint quest) => Journal?.Quest(quest) == QuestStatus.Completed;
    private bool MissionDone(uint mission) => Journal?.Mission(mission) == QuestStatus.Completed;
    private void UpdateNode(QuestNode node)
    {
        if (node.Quest is uint quest)
        {
            uint[] missions = Catalog.Tree(quest).ToArray();
            node.Count = $"{missions.Count(MissionDone)} / {missions.Length}";
            node.Done = Done(quest);
            node.Status = QuestText.Status(Journal!.Quest(quest));
            return;
        }
        int done = node.Quests.Count(Done);
        node.Count = $"{done} / {node.Quests.Length}";
        node.Done = node.Quests.Length > 0 && done == node.Quests.Length;
        node.Status = Tr.Text(node.Done ? "Completed" : node.Quests.Any(q => Journal!.Quest(q) != QuestStatus.NotStarted) ? "quest.status_in_progress" : "quest.status_not_started");
    }
    private bool Shown(uint quest, string search)
    {
        var status = Journal!.Quest(quest);
        bool state = StatusFilter.SelectedIndex switch
        {
            1 => status is QuestStatus.InProgress or QuestStatus.Delayed or QuestStatus.Paused,
            2 => status == QuestStatus.Completed,
            3 => status == QuestStatus.NotStarted,
            _ => true
        };
        if (!state || search.Length == 0) return state;
        var q = Catalog.Quests[quest];
        return $"{q.Key} {QuestText.Quest(quest)} {q.Name} {q.NameKo} {q.InternalName}".Contains(search, StringComparison.OrdinalIgnoreCase) ||
            Catalog.Tree(quest).Any(k => $"{k} {QuestText.Mission(k)} {Catalog.Missions[k].InternalName}".Contains(search, StringComparison.OrdinalIgnoreCase));
    }
    private QuestNode[] QuestNodes(IEnumerable<uint> quests, string search) =>
        quests.Where(q => Visible(q) && Shown(q, search)).Select(q => new QuestNode($"q{q}", QuestText.Quest(q), q, [q], [])).ToArray();
    private void Populate()
    {
        if (Tree is null || updating || DataContext is not MainViewModel) return;
        TreeTitle.Text = Tr.Text(Main ? "quest.chapters" : "quest.regions");
        var old = All(nodes).ToDictionary(n => n.Identity);
        string? identity = selected?.Identity;
        string search = Search.Text.Trim();
        var groups = new List<QuestNode>();
        if (Journal is not null && Main)
            foreach (var chapter in Catalog.Chapters)
            {
                var quests = QuestNodes(chapter.Quests, search);
                if (quests.Length > 0) groups.Add(new($"c{chapter.Key}", QuestText.Chapter(chapter), null, chapter.Quests.Where(Visible).ToArray(), quests) { Expanded = true });
            }
        else if (Journal is not null)
            foreach (var region in Catalog.Regions)
            {
                var sections = new List<QuestNode>();
                foreach (var section in region.Sections)
                {
                    var quests = QuestNodes(section.Quests, search);
                    if (quests.Length > 0) sections.Add(new($"s{region.Key}.{section.Index}", QuestText.Section(section), null, section.Quests.Where(Visible).ToArray(), quests) { Expanded = search.Length > 0 });
                }
                if (sections.Count > 0) groups.Add(new($"r{region.Key}", QuestText.Region(region), null,
                    region.Sections.SelectMany(s => s.Quests).Where(Visible).ToArray(), sections.ToArray()) { Expanded = true });
            }
        updating = true;
        try
        {
            nodes = groups.ToArray();
            foreach (var node in All(nodes))
            {
                UpdateNode(node);
                if (old.TryGetValue(node.Identity, out var prior)) node.Expanded |= prior.Expanded;
                node.Selected = node.Identity == identity;
            }
            selected = All(nodes).FirstOrDefault(n => n.Selected);
            Tree.ItemsSource = nodes;
        }
        finally { updating = false; }
        Count.Text = Journal is null ? Tr.Text("quest.load_prompt") : Tr.Format("quest.count",
            ("shown", All(nodes).Count(n => n.Quest.HasValue).ToString("N0")), ("total", AllQuests.Length.ToString("N0")),
            ("done", AllQuests.Count(Done).ToString("N0")), ("active", AllQuests.Count(q => Journal.Quest(q) == QuestStatus.InProgress).ToString("N0")));
        ShowDetails();
    }
    private void ShowDetails()
    {
        uint? row = (Rows.SelectedItem as QuestRow)?.Key;
        updating = true;
        try
        {
            bool group = selected is { Quest: null } && Journal is not null;
            Rows.Visibility = ActionButtons.Visibility = group ? Visibility.Collapsed : Visibility.Visible;
            GroupQuests.Visibility = group ? Visibility.Visible : Visibility.Collapsed;
            if (group)
            {
                ShowGroup(selected!);
                return;
            }
            GroupQuests.ItemsSource = Array.Empty<QuestGroupRow>();
            if (selected?.Quest is not uint quest || Journal is null)
            {
                Title.Text = Tr.Text(Journal is null ? "quest.load_prompt" : "quest.select");
                Summary.Text = "";
                Rows.ItemsSource = Array.Empty<QuestRow>();
                return;
            }
            var info = Catalog.Quests[quest];
            uint[] missions = Catalog.Tree(quest).ToArray();
            Title.Text = selected.Name;
            Summary.Text = Tr.Format("quest.summary", ("status", QuestText.Status(Journal.Quest(quest))),
                ("done", missions.Count(MissionDone).ToString("N0")), ("total", missions.Length.ToString("N0"))) + "  ·  " + info.InternalName;
            Rows.ItemsSource = missions.Select(key =>
            {
                var mission = Catalog.Missions[key];
                string stages = mission.Stages.Length == 0 ? "—" : $"{mission.Stages.Count(s => Journal.Stage(s) == QuestStatus.Completed)} / {mission.Stages.Length}";
                var status = Journal.Mission(key);
                return new QuestRow(key, Tr.Text(mission.Parent is null ? "quest.role_mission" : "quest.role_checkpoint"), QuestText.Mission(key),
                    mission.InternalName, QuestText.Status(status), stages, MissionDone(key), mission.Parent is not null, status == QuestStatus.NotStarted);
            }).ToArray();
            Rows.SelectedItem = Rows.Items.Cast<QuestRow>().FirstOrDefault(r => r.Key == row);
        }
        finally { updating = false; UpdateActions(); }
    }
    // Every quest under a chapter, region or faction that the search and status filter show, as the tree does.
    private void ShowGroup(QuestNode group)
    {
        var quests = All(group.Children).Where(n => n.Quest.HasValue).Select(n => n.Quest!.Value).ToArray();
        int done = quests.Count(Done), active = quests.Count(q => Journal!.Quest(q) == QuestStatus.InProgress);
        Title.Text = group.Name;
        Summary.Text = Tr.Format("quest.group_summary", ("total", quests.Length.ToString("N0")), ("done", done.ToString("N0")), ("active", active.ToString("N0")))
            + " · " + Tr.Text("quest.group_open_hint");
        Ui.SetRows(GroupQuests, quests.Select(q =>
        {
            uint[] missions = Catalog.Tree(q).ToArray();
            var status = Journal!.Quest(q);
            return new QuestGroupRow(q, QuestText.Quest(q), Catalog.Quests[q].InternalName, $"{missions.Count(MissionDone)} / {missions.Length}",
                QuestText.Status(status), status == QuestStatus.Completed, status == QuestStatus.NotStarted);
        }).ToArray());
        Ui.FitAutoColumns(GroupQuests);
    }
    /// <summary>Opens a quest of the group list in the tree: its chapter, region and faction expand, and it is selected.</summary>
    public void OpenQuest(uint quest)
    {
        var path = Path(nodes, quest);
        if (path is null) return;
        updating = true;
        try
        {
            foreach (var node in All(nodes).Where(n => n.Selected)) node.Selected = false;
            foreach (var node in path[..^1]) node.Expanded = true;
            path[^1].Selected = true;
        }
        finally { updating = false; }
        selected = path[^1];
        ShowDetails();
        // The tree draws the opened item on its next layout; bring it into view then.
        Tree.UpdateLayout();
        if (Container(Tree, path) is { } item) item.BringIntoView();
    }
    private static QuestNode[]? Path(IEnumerable<QuestNode> level, uint quest)
    {
        foreach (var node in level)
        {
            if (node.Quest == quest) return [node];
            if (Path(node.Children, quest) is { } below) return [node, .. below];
        }
        return null;
    }
    private static TreeViewItem? Container(ItemsControl parent, IEnumerable<QuestNode> path)
    {
        TreeViewItem? item = null;
        foreach (var node in path)
        {
            if (parent.ItemContainerGenerator.ContainerFromItem(node) is not TreeViewItem found) return item;
            found.UpdateLayout();
            parent = item = found;
        }
        return item;
    }
    private void OnOpenQuest(object sender, MouseButtonEventArgs e)
    {
        if (GroupQuests.SelectedItem is QuestGroupRow row && e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(GroupQuests, source) is DataGridRow) OpenQuest(row.Key);
    }
    private void OnGroupKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || GroupQuests.SelectedItem is not QuestGroupRow row) return;
        e.Handled = true;
        OpenQuest(row.Key);
    }
    private (uint Quest, uint Mission)? Target => selected?.Quest is uint quest && Rows.SelectedItem is QuestRow row ? (quest, row.Key) : null;
    /// <summary>The reset the selected checkpoint takes (Rollback, else Restart), and whether Complete can run on it.</summary>
    private ((CheckpointPlan? Plan, RecoveryBlock Block) Reset, (CheckpointPlan? Plan, RecoveryBlock Block) Complete)? Plans =>
        Journal is not null && Target is var (quest, mission)
            ? (QuestRecovery.ResolveReset(Journal, quest, mission), QuestRecovery.Plan(Journal, CheckpointAction.Skip, quest, mission)) : null;
    private void UpdateActions()
    {
        if (updating || Rows is null || DataContext is not MainViewModel) return;
        bool unlocked = Model.QuestRecoveryUnlocked;
        // A damaged journal holds back every edit, which the game has to have repaired first; otherwise recovery warns while on.
        if (Journal is { DamagedMissions.Count: > 0 }) Header.Notice.Show(QuestText.Block(RecoveryBlock.DamagedRows));
        else Header.Notice.Show(Journal is not null && unlocked ? Tr.Text("quest.banner") : "", warning: true);
        var plans = Plans;
        foreach (var (button, hint, block) in new[] { (ResetProgress, "quest.reset_progress_hint", plans?.Reset.Block), (Complete, "quest.complete_hint", plans?.Complete.Block) })
        {
            button.IsEnabled = unlocked && block == RecoveryBlock.None;
            // A disabled button says why in its tooltip.
            button.ToolTip = Journal is null ? Tr.Text(hint) : !unlocked ? Tr.Text("quest.recovery_off") : block is null ? Tr.Text("quest.select_checkpoint")
                : block == RecoveryBlock.None ? Tr.Text(hint) : QuestText.Block(block.Value);
        }
    }
    private void OnSelected(object sender, RoutedPropertyChangedEventArgs<object> e) { if (!updating) { selected = e.NewValue as QuestNode; ShowDetails(); } }
    private void OnRowsSelected(object sender, SelectionChangedEventArgs e) => UpdateActions();
    private void OnFilter(object sender, RoutedEventArgs e) => Populate();
    private TypingDelay? typing;
    private void OnSearch(object sender, TextChangedEventArgs e) => (typing ??= new(() => OnFilter(this, e))).Restart(sender);

    private static string List(IEnumerable<string> items)
    {
        string[] all = items.ToArray();
        const int Shown = 12;
        return string.Join(", ", all.Take(Shown)) + (all.Length > Shown ? ", " + Tr.Format("quest.more", ("count", (all.Length - Shown).ToString("N0"))) : "");
    }
    private static string Describe(CheckpointPlan plan)
    {
        var lines = new List<string>();
        void Missions(string key, uint[] keys) { if (keys.Length > 0) lines.Add($"• {Tr.Text(key)} ({keys.Length:N0}): {List(keys.Select(QuestText.Mission))}"); }
        void Stages(string key, uint[] keys) { if (keys.Length > 0) lines.Add($"• {Tr.Text(key)} ({keys.Length:N0}): {List(keys.Select(k => k.ToString()))}"); }
        Missions("quest.plan_started", plan.StartedMissions);
        Missions("quest.plan_closed", plan.ClosedMissions);
        Missions("quest.plan_deleted", plan.DeletedMissions);
        Stages("quest.plan_stages_started", plan.StartedStages);
        Stages("quest.plan_stages_added", plan.AddedStages);
        Stages("quest.plan_stages_closed", plan.ClosedStages);
        Stages("quest.plan_stages_deleted", plan.DeletedStages);
        Stages("quest.plan_stages_kept", plan.KeptStages);
        Missions("quest.plan_held", plan.HeldMissions);
        if (plan.ReopensQuest) lines.Add("• " + Tr.Text("quest.plan_reopens"));
        if (plan.StartsQuest) lines.Add("• " + Tr.Text("quest.plan_starts_quest"));
        return string.Join(Environment.NewLine, lines);
    }
    private async void OnRecover(object sender, RoutedEventArgs e)
    {
        if (Target is not var (quest, mission) || Plans is not { } plans) return;
        // Reset Progress rolls back to the checkpoint when anything follows it, otherwise restarts it; Complete skips it.
        var action = sender == ResetProgress ? plans.Reset.Plan?.Action ?? CheckpointAction.Restart : CheckpointAction.Skip;
        CheckpointPlan plan;
        try { plan = Model.PreviewQuestCheckpoint(action, quest, mission); }
        catch (Exception error) when (error is InvalidOperationException or System.IO.InvalidDataException) { Header.Notice.Show(error.Message); return; }
        string title = Tr.Text(MainViewModel.QuestActionKey(action));
        string message = Tr.Format("quest.confirm", ("action", title), ("name", QuestText.Mission(mission)), ("quest", QuestText.Quest(quest)), ("changes", Describe(plan)));
        if (plan.StartsUnstarted) message = Tr.Text("quest.confirm_unstarted_warning") + "\n\n" + message;
        if (ThemedMessageBox.Show(Window.GetWindow(this), message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await (action switch
        {
            CheckpointAction.Restart => Model.RestartQuestCheckpointAsync(quest, mission),
            CheckpointAction.Rollback => Model.RollbackQuestCheckpointAsync(quest, mission),
            _ => Model.SkipQuestCheckpointAsync(quest, mission)
        });
    }
}
