using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Autodesk.Navisworks.Api;
using SpatialClashGrouper.Core;

namespace SpatialClashGrouper.Navisworks2027
{
    internal sealed class GrouperWindow : Window
    {
        private readonly Document document;
        private readonly NavisworksDocument gateway;
        private readonly ListBox tests = new ListBox { SelectionMode = SelectionMode.Extended, MinHeight = 90 };
        private readonly ComboBox mode = new ComboBox { ItemsSource = new[] { "XY - horizontal only", "XYZ - horizontal radius + vertical band" }, SelectedIndex = 1 };
        private readonly ComboBox units = new ComboBox { ItemsSource = new[] { "Metres", "Millimetres", "Feet", "Inches" }, SelectedIndex = 0 };
        private readonly TextBox horizontal = new TextBox { Text = "2" };
        private readonly TextBox vertical = new TextBox { Text = "1" };
        private readonly TextBox extent = new TextBox { Text = "6" };
        private readonly CheckBox protect = new CheckBox { Content = "Protect existing groups and all their results", IsChecked = true };
        private readonly Button previewButton = new Button { Content = "Generate Preview" };
        private readonly Button applyButton = new Button { Content = "Apply Groups", IsEnabled = false };
        private readonly Button cancelButton = new Button { Content = "Cancel Calculation", IsEnabled = false };
        private readonly TextBlock status = new TextBlock { Text = "Select one or more tests. Preview does not modify the document.", TextWrapping = TextWrapping.Wrap };
        private readonly TextBlock documentUnits = new TextBlock();
        private readonly DataGrid groups = MakeGrid();
        private readonly DataGrid totals = MakeGrid();
        private readonly DataGrid members = MakeGrid();
        private readonly StackPanel settingsPanel = new StackPanel();
        private readonly StackPanel testActions = new StackPanel { Orientation = Orientation.Horizontal };
        private GroupingPreview? preview;
        private CancellationTokenSource? calculation;
        private bool closed;
        private bool applying;
        private bool busy;
        private int generation;

        public GrouperWindow(Document document)
        {
            this.document = document;
            gateway = new NavisworksDocument(document);
            Title = "Spatial Clash Grouper | Navisworks Manage 2027";
            Width = 1140; Height = 820; MinWidth = 840; MinHeight = 640;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(244, 246, 248));
            FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
            Content = BuildLayout();
            AddColumns(groups, ("Test", "TestName"), ("Proposed Group", "Name"), ("Clashes", "Count"), ("X (m)", "X"), ("Y (m)", "Y"), ("Z (m)", "Z"), ("Extent (m)", "Extent"));
            AddColumns(totals, ("Test", "TestName"), ("New Groups", "GroupCount"), ("Grouped Clashes", "GroupedCount"), ("Singletons", "SingletonCount"), ("Invalid Centres", "InvalidCount"), ("Protected", "ProtectedCount"));
            AddColumns(members, ("Clash GUID", "Id"), ("X (m)", "X"), ("Y (m)", "Y"), ("Z (m)", "Z"));
            groups.SelectionChanged += (_, __) => members.ItemsSource = (groups.SelectedItem as ProposedGroup)?.Group.Members;
            tests.ItemsSource = gateway.Tests();
            documentUnits.Text = "Document coordinates: " + document.Units + ". Preview coordinates and generated names use metres.";
            tests.SelectionChanged += (_, __) => InvalidatePreview();
            mode.SelectionChanged += (_, __) => { vertical.IsEnabled = mode.SelectedIndex == 1; InvalidatePreview(); };
            units.SelectionChanged += (_, __) => InvalidatePreview();
            horizontal.TextChanged += (_, __) => InvalidatePreview();
            vertical.TextChanged += (_, __) => InvalidatePreview();
            extent.TextChanged += (_, __) => InvalidatePreview();
            protect.Checked += (_, __) => InvalidatePreview();
            protect.Unchecked += (_, __) => InvalidatePreview();
            previewButton.Click += GeneratePreview;
            applyButton.Click += ApplyGroups;
            cancelButton.Click += (_, __) => calculation?.Cancel();
            document.TransactionEnded += DocumentChanged;
            document.UnitsChanged += DocumentChanged;
            Closing += OnClosing;
            Closed += (_, __) =>
            {
                closed = true; calculation?.Cancel();
                document.TransactionEnded -= DocumentChanged;
                document.UnitsChanged -= DocumentChanged;
            };
        }

        private UIElement BuildLayout()
        {
            var root = new Grid { Margin = new Thickness(22) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(245) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var heading = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
            heading.Children.Add(new TextBlock { Text = "SPATIAL CLASH GROUPER", FontSize = 25, FontWeight = FontWeights.SemiBold, Foreground = Brushes.DarkSlateGray });
            heading.Children.Add(new TextBlock { Text = "Select  /  Configure  /  Preview  /  Apply", Margin = new Thickness(0, 4, 0, 0) });
            root.Children.Add(heading);
            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            var testPanel = new DockPanel { Margin = new Thickness(0, 0, 20, 0) };
            var label = new TextBlock { Text = "CLASH TESTS  (Ctrl/Shift for multiple selection)", Margin = new Thickness(0, 0, 0, 8), FontWeight = FontWeights.SemiBold };
            DockPanel.SetDock(label, Dock.Top); testPanel.Children.Add(label);
            var all = new Button { Content = "Select All", Margin = new Thickness(0, 6, 8, 0) };
            all.Click += (_, __) => tests.SelectAll();
            var refresh = new Button { Content = "Refresh Tests", Margin = new Thickness(0, 6, 0, 0) };
            refresh.Click += (_, __) => { try { InvalidatePreview(); tests.ItemsSource = gateway.Tests(); } catch (Exception error) { ShowError(error); } };
            testActions.Children.Add(all); testActions.Children.Add(refresh);
            DockPanel.SetDock(testActions, Dock.Bottom); testPanel.Children.Add(testActions); testPanel.Children.Add(tests);
            top.Children.Add(testPanel);
            settingsPanel.Children.Add(Field("Proximity mode", mode));
            settingsPanel.Children.Add(Field("Input distance units", units));
            settingsPanel.Children.Add(Field("Horizontal proximity", horizontal));
            settingsPanel.Children.Add(Field("Vertical proximity (XYZ only)", vertical));
            settingsPanel.Children.Add(Field("Maximum group extent", extent));
            protect.Margin = new Thickness(0, 9, 0, 5); settingsPanel.Children.Add(protect);
            settingsPanel.Children.Add(new TextBlock { Text = "Extent = bounding-box diagonal in XY or XYZ. Singletons stay ungrouped. Existing groups are retained, even when emptied.", TextWrapping = TextWrapping.Wrap });
            var scroll = new ScrollViewer { Content = settingsPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Grid.SetColumn(scroll, 1); top.Children.Add(scroll); Grid.SetRow(top, 1); root.Children.Add(top);
            documentUnits.Margin = new Thickness(0, 12, 0, 12); documentUnits.TextWrapping = TextWrapping.Wrap;
            Grid.SetRow(documentUnits, 2); root.Children.Add(documentUnits);
            var tabs = new TabControl();
            tabs.Items.Add(new TabItem { Header = "Proposed Groups", Content = groups });
            tabs.Items.Add(new TabItem { Header = "Per-Test Counts", Content = totals });
            tabs.Items.Add(new TabItem { Header = "Selected Group Members", Content = members });
            Grid.SetRow(tabs, 3); root.Children.Add(tabs);
            var footer = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            footer.Children.Add(status);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            foreach (var button in new[] { previewButton, applyButton, cancelButton })
            { button.Padding = new Thickness(14, 7, 14, 7); button.Margin = new Thickness(0, 0, 10, 0); buttons.Children.Add(button); }
            footer.Children.Add(buttons); Grid.SetRow(footer, 4); root.Children.Add(footer);
            return root;
        }
        private static UIElement Field(string label, Control input)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(205) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            input.MinHeight = 25; Grid.SetColumn(input, 1); grid.Children.Add(input); return grid;
        }
        private static DataGrid MakeGrid() => new DataGrid
        {
            IsReadOnly = true, AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false,
            EnableRowVirtualization = true, EnableColumnVirtualization = true, SelectionMode = DataGridSelectionMode.Single,
            HeadersVisibility = DataGridHeadersVisibility.Column
        };
        private static void AddColumns(DataGrid grid, params (string header, string path)[] columns)
        {
            foreach (var column in columns)
                grid.Columns.Add(new DataGridTextColumn { Header = column.header, Binding = new System.Windows.Data.Binding(column.path), Width = DataGridLength.SizeToHeader });
        }
        private void InvalidatePreview()
        {
            generation++; calculation?.Cancel(); preview = null; applyButton.IsEnabled = false;
            groups.ItemsSource = null; totals.ItemsSource = null; members.ItemsSource = null;
            if (!busy) status.Text = "Preview required. No document changes have been made by this preview.";
        }
        private void DocumentChanged(object? sender, EventArgs e)
        {
            if (closed || applying) return;
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(() => DocumentChanged(sender, e))); return; }
            InvalidatePreview();
            documentUnits.Text = "Document coordinates: " + document.Units + ". Preview coordinates and generated names use metres.";
        }
        private GroupingSettings ReadSettings()
        {
            Units inputUnits = units.SelectedIndex == 1 ? Units.Millimeters : units.SelectedIndex == 2 ? Units.Feet : units.SelectedIndex == 3 ? Units.Inches : Units.Meters;
            double factor = UnitConversion.ScaleFactor(inputUnits, Units.Meters);
            return new GroupingSettings(Parse(horizontal.Text) * factor, mode.SelectedIndex == 0 ? 1 : Parse(vertical.Text) * factor, Parse(extent.Text) * factor,
                mode.SelectedIndex == 0 ? ProximityMode.XY : ProximityMode.XYZ, protect.IsChecked == true);
        }
        private static double Parse(string text)
        {
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out double value) || value <= 0 || double.IsNaN(value) || double.IsInfinity(value))
                throw new ArgumentException("Enter positive, finite distances using your Windows decimal separator. Thousands separators are not accepted.");
            return value;
        }
        private void SetBusy(bool value)
        {
            busy = value; settingsPanel.IsEnabled = !value; tests.IsEnabled = !value; testActions.IsEnabled = !value;
            previewButton.IsEnabled = !value; cancelButton.IsEnabled = value && !applying;
            applyButton.IsEnabled = !value && preview != null && preview.Groups.Count > 0;
        }
        private async void GeneratePreview(object sender, RoutedEventArgs e)
        {
            CancellationTokenSource? source = null;
            try
            {
                InvalidatePreview();
                var ids = tests.SelectedItems.Cast<TestChoice>().Select(t => t.Id).ToArray();
                if (ids.Length == 0) throw new InvalidOperationException("Select at least one Clash Detective test.");
                var settings = ReadSettings();
                source = new CancellationTokenSource(); calculation = source;
                int currentGeneration = generation;
                SetBusy(true); status.Text = "Reading clash centres and metadata on the Navisworks thread...";
                await Dispatcher.Yield(DispatcherPriority.Background);
                source.Token.ThrowIfCancellationRequested();
                var snapshot = gateway.Capture(ids, settings.ProtectExistingGroups);
                status.Text = "Calculating spatial groups. The document remains unchanged...";
                var result = await Task.Run(() => new PreviewBuilder().Build(snapshot, settings, source.Token), source.Token);
                source.Token.ThrowIfCancellationRequested();
                if (closed || currentGeneration != generation) return;
                preview = result; groups.ItemsSource = result.Groups; totals.ItemsSource = result.Tests;
                status.Text = string.Format(CultureInfo.CurrentCulture,
                    "Preview: {0} groups / {1} clashes. {2} singletons, {3} protected, {4} invalid centres left unchanged. Review Per-Test Counts before applying.",
                    result.Groups.Count, result.Groups.Sum(g => g.Count), result.Tests.Sum(t => t.SingletonCount), result.Tests.Sum(t => t.ProtectedCount), result.Tests.Sum(t => t.InvalidCount));
            }
            catch (OperationCanceledException) { if (!closed) status.Text = "Calculation canceled or preview invalidated. No document edits were made."; }
            catch (Exception error) { if (!closed) ShowError(error); }
            finally
            {
                if (ReferenceEquals(calculation, source)) calculation = null;
                source?.Dispose();
                if (!closed) SetBusy(false);
            }
        }
        private void ApplyGroups(object sender, RoutedEventArgs e)
        {
            var plan = preview;
            if (plan == null || plan.Groups.Count == 0) return;
            string undo = document.IsUndoDisabled ? "Undo is currently DISABLED. Native undo will not be available." : "The SDK records this batch as one native undo operation; verify Undo/Redo on your project copy.";
            if (MessageBox.Show(this, "Create " + plan.Groups.Count + " native groups across " + plan.Tests.Count + " tests?\n\nSave a separate backup before proceeding.\n" + undo +
                "\n\nApply cannot be canceled mid-write. Existing result objects are moved, not recreated. Group status and assignment are not set.", "Apply Spatial Groups", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
            applying = true; SetBusy(true); status.Text = "Applying native groups and checking result metadata...";
            try
            {
                new ApplyCoordinator().Apply(gateway, plan);
                InvalidatePreview();
                status.Text = "Grouping completed. Result identities and scalar metadata were verified. Saved viewpoint content and Undo/Redo require in-host acceptance checks.";
                tests.ItemsSource = gateway.Tests();
            }
            catch (Exception error) { InvalidatePreview(); ShowError(error); }
            finally { applying = false; SetBusy(false); }
        }
        private void ShowError(Exception error)
        {
            status.Text = error.Message;
            MessageBox.Show(this, error.ToString(), "Spatial Clash Grouper", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        private void OnClosing(object? sender, CancelEventArgs e)
        {
            if (applying) e.Cancel = true;
            else calculation?.Cancel();
        }
    }
}
