using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace BUtil.UI.Controls;

public partial class TaskExecuterView : UserControl
{
    public TaskExecuterView()
    {
        InitializeComponent();

        DataContext = new TaskExecuterViewModel("error");
        ProgressExpander.PropertyChanged += OnProgressExpanderPropertyChanged;
        DataContextChanged += OnDataContextChanged;
        UpdateProgressLayout();
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        UpdateProgressLayout();
    }

    private void OnProgressExpanderPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Expander.IsExpandedProperty)
            UpdateProgressLayout();
    }

    private void UpdateProgressLayout()
    {
        var expanded = ProgressExpander.IsExpanded;
        ProgressExpander.VerticalAlignment = expanded ? VerticalAlignment.Stretch : VerticalAlignment.Top;
        ProgressExpander.MinHeight = expanded ? 160 : 0;
        LayoutGrid.RowDefinitions[0].Height = expanded
            ? new GridLength(1, GridUnitType.Star)
            : GridLength.Auto;
    }
}
