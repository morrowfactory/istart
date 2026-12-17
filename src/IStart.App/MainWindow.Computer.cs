using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace IStart;

public partial class MainWindow
{
    private static readonly Guid ComputerCategory = new("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private bool computerView;
    private bool readingComputer;
    private Task<ComputerSnapshot>? computerRead;
    internal ComputerSnapshot? computer;
    private ComputerSnapshot? renderedComputer;
    private string? computerQuery, computerLanguage;

    private async Task<bool> RefreshComputer()
    {
        if (readingComputer || computerRead is { IsCompleted: false }) return false;
        if (!readWebsiteSources) return true;
        readingComputer = true;
        var language = L.Current.Language;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            computerRead = Task.Run(() => ComputerItems.Read(timeout.Token), timeout.Token);
            var result = await computerRead.WaitAsync(timeout.Token);
            if (language != L.Current.Language) return false;
            computer = result;
            return true;
        }
        catch (OperationCanceledException) { if (computerView) SearchStatus.Text = L.T("设备读取超时；已显示的入口仍可用，重新打开此页重试。"); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        { if (computerView) SearchStatus.Text = L.T("部分系统入口暂不可读取，请重新打开此页重试。"); }
        finally
        {
            readingComputer = false;
            if (computerView && language != L.Current.Language) QueueMenuRefresh(true);
        }
        return false;
    }

    private void RenderComputer()
    {
        var query = SearchBox.Text.Trim();
        if (computerQuery == query && computerLanguage == L.Current.Language
            && (ReferenceEquals(computer, renderedComputer) || computer is not null && renderedComputer is not null
                && computer.PanelUnavailable == renderedComputer.PanelUnavailable
                && computer.Drives.SequenceEqual(renderedComputer.Drives)
                && computer.ControlPanel.SequenceEqual(renderedComputer.ControlPanel))) return;
        renderedComputer = computer;
        computerQuery = query;
        computerLanguage = L.Current.Language;
        ComputerPanel.Children.Clear();
        bool Match(ComputerItem item) => item.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase)
            || item.Target.Contains(query, StringComparison.OrdinalIgnoreCase);
        void Divider()
        {
            if (ComputerPanel.Children.Count == 0) return;
            var line = new Border { Height = 1, Margin = new Thickness(9, 8, 9, 8) };
            line.SetResourceReference(BackgroundProperty, "Divider");
            ComputerPanel.Children.Add(line);
        }
        Button CreateItem(ComputerItem item)
        {
            var content = new StackPanel();
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            var icon = new Image { Width = 21, Height = 21, Margin = new Thickness(0, 0, 9, 0) };
            ShellIcon.SetTarget(icon, item.Target);
            row.Children.Add(icon);
            var title = new TextBlock { Text = item.Title, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(title, 1);
            row.Children.Add(title);
            content.Children.Add(row);
            if (item.UsedPercent is double percent)
            {
                var capacity = new ProgressBar { Value = percent, Maximum = 100, Height = 3, BorderThickness = new Thickness(0), Margin = new Thickness(0, 4, 0, 3) };
                capacity.SetResourceReference(BackgroundProperty, "Divider");
                capacity.SetResourceReference(ForegroundProperty, "Accent");
                content.Children.Add(capacity);
            }
            if (item.Detail.Length > 0)
            {
                var detail = new TextBlock { Text = item.Detail, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
                detail.SetResourceReference(ForegroundProperty, "TextSecondary");
                content.Children.Add(detail);
            }
            var button = new Button { Style = (Style)FindResource("ComputerItem"), Content = content,
                ToolTip = item.Detail.Length > 0 ? item.Title + "\n" + item.Detail : item.Title };
            System.Windows.Automation.AutomationProperties.SetName(button, item.Title);
            if (item.Detail.Length > 0) button.MinHeight = 62;
            button.Click += (_, _) => OpenComputerItem(item);
            return button;
        }
        var drives = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        foreach (var item in computer?.Drives.Where(Match) ?? []) drives.Children.Add(CreateItem(item));
        if (computer is null || drives.Children.Count > 0)
        {
            ComputerPanel.Children.Add(new TextBlock { Text = L.T("设备和驱动器"), FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(9, 6, 0, 4) });
            ComputerPanel.Children.Add(drives);
        }
        if (computer is null) ComputerPanel.Children.Add(new TextBlock { Text = L.T("正在读取硬盘分区…") });
        var system = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        System.Windows.Automation.AutomationProperties.SetName(system, L.T("系统入口"));
        foreach (var item in new[] { new ComputerItem(L.T("回收站"), ComputerItems.RecycleBin), new ComputerItem(L.T("网络"), ComputerItems.Network), new ComputerItem(L.T("控制面板"), ComputerItems.ControlPanel) }.Where(Match))
            system.Children.Add(CreateItem(item));
        if (system.Children.Count > 0)
        {
            Divider();
            ComputerPanel.Children.Add(system);
        }
        var expanded = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        foreach (var item in computer?.ControlPanel.Where(Match) ?? []) expanded.Children.Add(CreateItem(item));
        if (computer?.PanelUnavailable == true) expanded.Children.Add(new TextBlock { Text = L.T("无法展开系统项目；可点击上方控制面板打开原生窗口。"), TextWrapping = TextWrapping.Wrap });
        if (expanded.Children.Count > 0 || query.Length == 0)
        {
            Divider();
            ComputerPanel.Children.Add(new Expander { Style = (Style)FindResource("ComputerCategories"), Header = L.T("控制面板分类"), IsExpanded = true, Content = expanded });
        }
        if (ComputerPanel.Children.Count == 0)
            ComputerPanel.Children.Add(new TextBlock { Text = L.T("没有匹配的系统项目。"), Margin = new Thickness(9, 10, 0, 0) });
        SearchStatus.Text = L.T("硬盘分区、回收站、网络与控制面板；点击打开 Windows 原生页面。");
    }

    private void OpenComputerItem(ComputerItem item)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true, ArgumentList = { item.Target } });
            StatusText.Text = L.T("已交给 Windows 打开。");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        { StatusText.Text = L.T("Windows 暂时无法打开此项目，请检查设备或系统策略。"); }
    }
}
