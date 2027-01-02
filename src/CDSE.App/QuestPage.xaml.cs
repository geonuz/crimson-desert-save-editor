using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using CDSE.Core.Saves;

namespace CDSE.App;

public sealed record QuestRow(uint Key, string Role, string Name, string InternalName, string Status, string Stages, bool Done, bool IsChild = false, bool Dim = false)
{
    public string DisplayName => IsChild ? "   └  " + Name : Name;
}
public sealed record QuestGroupRow(uint Key, string Name, string InternalName, string Progress, string Status, bool Done, bool Dim);

public partial class QuestPage : UserControl
{
    private static QuestCatalog Catalog => QuestCatalog.Shared;
    private static bool Visible(uint quest) => !DlcContent.Hidden || !DlcContent.Shared.Quests.Contains(quest);
    private MainViewModel Model => (MainViewModel)DataContext;
    private QuestJournalState? Journal => Model.QuestJournal;
    public string Kind { get; set; } = "main";
    private bool Main => Kind == "main";
    private uint[] AllQuests => Catalog.Quests.Values.Where(q => q.IsMain == Main && Visible(q.Key)).Select(q => q.Key).ToArray();
    private JournalNode[] nodes = [];
    private JournalNode? selected;
    private bool updating;
    public QuestPage()
    {
        InitializeComponent();
        TypingDelay.Bind(Search, Populate);
        Loaded += (_, _) => Header.HelpTopic = Main ? "quest.main_title" : "quest.faction_title";
        Ui.Follow(this, nameof(MainViewModel.QuestJournal), Populate);
        Ui.Follow(this, nameof(MainViewModel.QuestRecoveryUnlocked), UpdateActions);
    }
    private bool Done(uint quest) => Journal?.Quest(quest) == QuestStatus.Completed;
    private bool MissionDone(uint mission) => Journal?.Mission(mission) == QuestStatus.Completed;
    private void UpdateNode(JournalNode node)
    {
        if (node.Key is uint quest)
        {
            uint[] missions = Catalog.Tree(quest).ToArray();
            node.Count = $"{missions.Count(MissionDone)} / {missions.Length}";
            node.Done = Done(quest);
            node.Status = QuestText.Status(Journal!.Quest(quest));
            return;
        }
        int done = node.Keys.Count(Done);
        node.Count = $"{done} / {node.Keys.Length}";
        node.Done = node.Keys.Length > 0 && done == node.Keys.Length;
        node.Status = Tr.Text(node.Done ? "Completed" : node.Keys.Any(q => Journal!.Quest(q) != QuestStatus.NotStarted) ? "quest.status_in_progress" : "quest.status_not_started");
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
    private JournalNode[] QuestNodes(IEnumerable<uint> quests, string search) =>
        quests.Where(q => Visible(q) && Shown(q, search)).Select(q => new JournalNode($"q{q}", QuestText.Quest(q), q, [q], [])).ToArray();
    private void Populate()
    {
        if (Tree is null || updating || DataContext is not MainViewModel) return;
        TreeTitle.Text = Tr.Text(Main ? "quest.chapters" : "quest.regions");
        string search = Search.Text.Trim();
        var groups = new List<JournalNode>();
        if (Journal is not null && Main)
            foreach (var chapter in Catalog.Chapters)
            {
                var quests = QuestNodes(chapter.Quests, search);
                if (quests.Length > 0) groups.Add(new($"c{chapter.Key}", QuestText.Chapter(chapter), null, chapter.Quests.Where(Visible).ToArray(), quests) { Expanded = true });
            }
        else if (Journal is not null)
            foreach (var region in Catalog.Regions)
            {
                var sections = new List<JournalNode>();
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
            var old = nodes;
            nodes = groups.ToArray();
            foreach (var node in JournalNode.All(nodes)) UpdateNode(node);
            selected = JournalNode.Restore(nodes, old, selected);
            Tree.ItemsSource = nodes;
        }
        finally { updating = false; }
        Count.Text = Journal is null ? Tr.Text("quest.load_prompt") : Tr.Format("quest.count",
            ("shown", JournalNode.All(nodes).Count(n => n.Key.HasValue).ToString("N0")), ("total", AllQuests.Length.ToString("N0")),
            ("done", AllQuests.Count(Done).ToString("N0")), ("active", AllQuests.Count(q => Journal.Quest(q) == QuestStatus.InProgress).ToString("N0")));
        ShowDetails();
    }
    private void ShowDetails()
    {
        uint? row = (Rows.SelectedItem as QuestRow)?.Key;
        updating = true;
        try
        {
            bool group = selected is { Key: null } && Journal is not null;
            Ui.Show(!group, Rows, ActionButtons);
            Ui.Show(group, GroupQuests);
            if (group)
            {
                ShowGroup(selected!);
                return;
            }
            GroupQuests.ItemsSource = Array.Empty<QuestGroupRow>();
            if (selected?.Key is not uint quest || Journal is null)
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
    private void ShowGroup(JournalNode group)
    {
        var quests = JournalNode.All(group.Children).Where(n => n.Key.HasValue).Select(n => n.Key!.Value).ToArray();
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
    public void OpenQuest(uint quest)
    {
        var path = Path(nodes, quest);
        if (path is null) return;
        updating = true;
        try
        {
            foreach (var node in JournalNode.All(nodes).Where(n => n.Selected)) node.Selected = false;
            foreach (var node in path[..^1]) node.Expanded = true;
            path[^1].Selected = true;
        }
        finally { updating = false; }
        selected = path[^1];
        ShowDetails();
        Tree.UpdateLayout();
        if (Container(Tree, path) is { } item) item.BringIntoView();
    }
    private static JournalNode[]? Path(IEnumerable<JournalNode> level, uint quest)
    {
        foreach (var node in level)
        {
            if (node.Key == quest) return [node];
            if (Path(node.Children, quest) is { } below) return [node, .. below];
        }
        return null;
    }
    private static TreeViewItem? Container(ItemsControl parent, IEnumerable<JournalNode> path)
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
    private (uint Quest, uint Mission)? Target => selected?.Key is uint quest && Rows.SelectedItem is QuestRow row ? (quest, row.Key) : null;
    private ((CheckpointPlan? Plan, RecoveryBlock Block) Reset, (CheckpointPlan? Plan, RecoveryBlock Block) Complete)? Plans =>
        Journal is not null && Target is var (quest, mission)
            ? (QuestRecovery.ResolveReset(Journal, quest, mission), QuestRecovery.Plan(Journal, CheckpointAction.Skip, quest, mission)) : null;
    private void UpdateActions()
    {
        if (updating || Rows is null || DataContext is not MainViewModel) return;
        bool unlocked = Model.QuestRecoveryUnlocked;
        if (Journal is { DamagedMissions.Count: > 0 }) Header.Notice.Show(QuestText.Block(RecoveryBlock.DamagedRows));
        else Header.Notice.Show(Journal is not null && unlocked ? Tr.Text("quest.banner") : "", warning: true);
        var plans = Plans;
        foreach (var (button, hint, block) in new[] { (ResetProgress, "quest.reset_progress_hint", plans?.Reset.Block), (Complete, "quest.complete_hint", plans?.Complete.Block) })
        {
            button.IsEnabled = unlocked && block == RecoveryBlock.None;
            button.ToolTip = Journal is null ? Tr.Text(hint) : !unlocked ? Tr.Text("quest.recovery_off") : block is null ? Tr.Text("quest.select_checkpoint")
                : block == RecoveryBlock.None ? Tr.Text(hint) : QuestText.Block(block.Value);
        }
    }
    private void OnSelected(object sender, RoutedPropertyChangedEventArgs<object> e) { if (!updating) { selected = e.NewValue as JournalNode; ShowDetails(); } }
    private void OnRowsSelected(object sender, SelectionChangedEventArgs e) => UpdateActions();
    private void OnFilter(object sender, RoutedEventArgs e) => Populate();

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
        var action = sender == ResetProgress ? plans.Reset.Plan?.Action ?? CheckpointAction.Restart : CheckpointAction.Skip;
        CheckpointPlan plan;
        try { plan = Model.PreviewQuestCheckpoint(action, quest, mission); }
        catch (Exception error) when (error is InvalidOperationException or System.IO.InvalidDataException) { Header.Notice.Show(error.Message); return; }
        string title = Tr.Text(MainViewModel.QuestActionKey(action));
        string message = Tr.Format("quest.confirm", ("action", title), ("name", QuestText.Mission(mission)), ("quest", QuestText.Quest(quest)), ("changes", Describe(plan)));
        if (plan.StartsUnstarted) message = Tr.Text("quest.confirm_unstarted_warning") + "\n\n" + message;
        if (ThemedMessageBox.Show(Window.GetWindow(this), message, title, MessageBoxButton.YesNo, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await (action switch
        {
            CheckpointAction.Restart => Model.RestartQuestCheckpointAsync(quest, mission),
            CheckpointAction.Rollback => Model.RollbackQuestCheckpointAsync(quest, mission),
            _ => Model.SkipQuestCheckpointAsync(quest, mission)
        });
    }
}
