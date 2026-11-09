using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace SSMS
{
    public partial class QueryTabControl : UserControl
    {
        public class InsertMappingItem
        {
            public int Number { get; set; }
            public string ColumnName { get; set; } = string.Empty;
            public string Arrow => "→";
            public string ValueExpression { get; set; } = string.Empty;
            public string Status { get; set; } = string.Empty;
            public SolidColorBrush StatusBrush { get; set; } = Brushes.LightGreen;
            public bool IsMismatch { get; set; }
            public int ColumnLineNumber { get; set; }
            public int ValueLineNumber { get; set; }
        }

        private sealed record MappingTabInfo(string TableName);

        public void ShowInsertMappingTab(JsonElement payload)
        {
            string tableName = payload.TryGetProperty("tableName", out var tProp) ? tProp.GetString() ?? "Table" : "Table";
            bool isSelect = payload.TryGetProperty("isSelect", out var sProp) && sProp.GetBoolean();

            var columns = new List<(string Name, int LineNumber)>();
            if (payload.TryGetProperty("columns", out var colsProp) && colsProp.ValueKind == JsonValueKind.Array)
            {
                foreach (var col in colsProp.EnumerateArray())
                {
                    string name = col.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                    int line = col.TryGetProperty("lineNumber", out var l) ? l.GetInt32() : 0;
                    columns.Add((name, line));
                }
            }

            var values = new List<(string Text, int LineNumber)>();
            if (payload.TryGetProperty("values", out var valsProp) && valsProp.ValueKind == JsonValueKind.Array)
            {
                foreach (var val in valsProp.EnumerateArray())
                {
                    string text = val.TryGetProperty("text", out var t) ? t.GetString() ?? "" : "";
                    int line = val.TryGetProperty("lineNumber", out var l) ? l.GetInt32() : 0;
                    values.Add((text, line));
                }
            }

            int maxCount = Math.Max(columns.Count, values.Count);
            var items = new List<InsertMappingItem>(maxCount);

            var matchedBrush = (SolidColorBrush)new BrushConverter().ConvertFromString("#4EC9B0")!;
            var missingValBrush = (SolidColorBrush)new BrushConverter().ConvertFromString("#F44336")!;
            var missingColBrush = (SolidColorBrush)new BrushConverter().ConvertFromString("#FFB74D")!;

            for (int i = 0; i < maxCount; i++)
            {
                bool hasCol = i < columns.Count;
                bool hasVal = i < values.Count;

                var item = new InsertMappingItem
                {
                    Number = i + 1,
                    ColumnName = hasCol ? columns[i].Name : "(Missing Column)",
                    ValueExpression = hasVal ? values[i].Text : "(Missing Value)",
                    ColumnLineNumber = hasCol ? columns[i].LineNumber : 0,
                    ValueLineNumber = hasVal ? values[i].LineNumber : 0
                };

                if (hasCol && hasVal)
                {
                    item.Status = "✓ Match";
                    item.StatusBrush = matchedBrush;
                    item.IsMismatch = false;
                }
                else if (hasCol && !hasVal)
                {
                    item.Status = "⚠️ Missing Value";
                    item.StatusBrush = missingValBrush;
                    item.IsMismatch = true;
                }
                else
                {
                    item.Status = "⚠️ Extra Value";
                    item.StatusBrush = missingColBrush;
                    item.IsMismatch = true;
                }

                items.Add(item);
            }

            // Remove existing mapping tab for this table if already open
            var existingTab = TabResults.Items.OfType<TabItem>()
                .FirstOrDefault(t => t.Tag is MappingTabInfo m && m.TableName.Equals(tableName, StringComparison.OrdinalIgnoreCase));
            if (existingTab != null)
            {
                TabResults.Items.Remove(existingTab);
            }

            var mappingTab = new TabItem
            {
                Tag = new MappingTabInfo(tableName),
                ToolTip = $"Insert Mapping: {tableName}"
            };

            var header = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            header.Children.Add(new TextBlock
            {
                Text = $"Mapping: {tableName}",
                MaxWidth = 220,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            });

            var closeButton = new Button
            {
                Content = "x",
                ToolTip = "Close mapping tab"
            };
            closeButton.SetResourceReference(StyleProperty, "SchemaTabCloseButton");
            closeButton.Click += (_, e) =>
            {
                e.Handled = true;
                TabResults.Items.Remove(mappingTab);
                if (TabResults.SelectedItem == null)
                {
                    TabResults.SelectedIndex = 0;
                }
            };
            header.Children.Add(closeButton);
            mappingTab.Header = header;

            var contextMenu = new ContextMenu();
            var closeItem = new MenuItem { Header = "Close" };
            closeItem.Click += (_, _) =>
            {
                TabResults.Items.Remove(mappingTab);
                if (TabResults.SelectedItem == null) TabResults.SelectedIndex = 0;
            };
            contextMenu.Items.Add(closeItem);
            mappingTab.ContextMenu = contextMenu;

            mappingTab.Content = CreateInsertMappingTabContent(mappingTab, tableName, isSelect, items, columns.Count, values.Count);

            TabResults.Items.Add(mappingTab);
            TabResults.SelectedItem = mappingTab;

            // Ensure Results pane is expanded if too small
            if (ResultsRow.ActualHeight < ResultsMinHeight || ResultsRow.Height.Value < 120)
            {
                double availableHeight = Math.Max(0, QueryLayoutGrid.ActualHeight - EditorResultsSplitter.ActualHeight);
                if (availableHeight > EditorMinHeight + ResultsMinHeight)
                {
                    double desiredResultsHeight = Math.Min(320, availableHeight * 0.45);
                    double desiredEditorHeight = availableHeight - desiredResultsHeight;
                    ResizeEditorResultsTo(desiredEditorHeight);
                }
            }
        }

        private FrameworkElement CreateInsertMappingTabContent(
            TabItem mappingTab,
            string tableName,
            bool isSelect,
            List<InsertMappingItem> allItems,
            int colCount,
            int valCount)
        {
            var root = new Grid
            {
                Background = (SolidColorBrush)new BrushConverter().ConvertFromString("#1E1E1E")!
            };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // 1. Toolbar
            var toolbar = new Grid
            {
                Background = (SolidColorBrush)new BrushConverter().ConvertFromString("#252526")!,
                Height = 38
            };
            toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var leftPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };

            leftPanel.Children.Add(new TextBlock
            {
                Text = $"INSERT INTO {tableName}",
                Foreground = Brushes.White,
                FontWeight = FontWeights.SemiBold,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            });

            var modeBorder = new Border
            {
                Background = (SolidColorBrush)new BrushConverter().ConvertFromString("#2D2D30")!,
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            modeBorder.Child = new TextBlock
            {
                Text = isSelect ? "SELECT Source" : "VALUES Source",
                Foreground = (SolidColorBrush)new BrushConverter().ConvertFromString("#9CDCFE")!,
                FontSize = 11
            };
            leftPanel.Children.Add(modeBorder);

            var countsBorder = new Border
            {
                Background = (SolidColorBrush)new BrushConverter().ConvertFromString("#2D2D30")!,
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(6, 2, 6, 2),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            countsBorder.Child = new TextBlock
            {
                Text = $"{colCount} cols | {valCount} vals",
                Foreground = (SolidColorBrush)new BrushConverter().ConvertFromString("#CCCCCC")!,
                FontSize = 11
            };
            leftPanel.Children.Add(countsBorder);

            bool hasMismatch = colCount != valCount;
            var statusBadge = new Border
            {
                Background = (SolidColorBrush)new BrushConverter().ConvertFromString(hasMismatch ? "#4A2020" : "#1B3D20")!,
                BorderBrush = (SolidColorBrush)new BrushConverter().ConvertFromString(hasMismatch ? "#F44336" : "#4CAF50")!,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(8, 2, 8, 2),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            statusBadge.Child = new TextBlock
            {
                Text = hasMismatch
                    ? $"⚠️ Mismatch ({Math.Abs(colCount - valCount)} difference)"
                    : "✓ All Items Matched",
                Foreground = (SolidColorBrush)new BrushConverter().ConvertFromString(hasMismatch ? "#FF8A80" : "#A5D6A7")!,
                FontWeight = FontWeights.SemiBold,
                FontSize = 11
            };
            leftPanel.Children.Add(statusBadge);

            toolbar.Children.Add(leftPanel);

            // Right Panel: Filter & Buttons
            var rightPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            Grid.SetColumn(rightPanel, 2);

            var searchBox = new TextBox
            {
                Width = 200,
                Height = 24,
                Background = (SolidColorBrush)new BrushConverter().ConvertFromString("#1E1E1E")!,
                Foreground = (SolidColorBrush)new BrushConverter().ConvertFromString("#D4D4D4")!,
                BorderBrush = (SolidColorBrush)new BrushConverter().ConvertFromString("#3C3C3C")!,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(6, 0, 6, 0),
                Margin = new Thickness(0, 0, 8, 0),
                ToolTip = "Filter by column, value, or row number"
            };

            var copyButton = CreateSchemaActionButton("Copy Mapping");
            copyButton.Margin = new Thickness(0, 0, 6, 0);

            var closeTabButton = CreateSchemaActionButton("Close Tab");
            closeTabButton.Click += (_, _) =>
            {
                TabResults.Items.Remove(mappingTab);
                if (TabResults.SelectedItem == null) TabResults.SelectedIndex = 0;
            };

            rightPanel.Children.Add(searchBox);
            rightPanel.Children.Add(copyButton);
            rightPanel.Children.Add(closeTabButton);

            toolbar.Children.Add(rightPanel);
            root.Children.Add(toolbar);

            // 2. DataGrid
            var dataGrid = new DataGrid
            {
                AutoGenerateColumns = false,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                IsReadOnly = true,
                SelectionMode = DataGridSelectionMode.Single,
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
                HorizontalGridLinesBrush = (SolidColorBrush)new BrushConverter().ConvertFromString("#2B2B2B")!,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                RowHeight = 26,
                FontSize = 12
            };
            Grid.SetRow(dataGrid, 1);

            dataGrid.Columns.Add(new DataGridTextColumn
            {
                Header = "#",
                Binding = new Binding("Number"),
                Width = new DataGridLength(45),
                ElementStyle = new Style(typeof(TextBlock))
                {
                    Setters =
                    {
                        new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Center),
                        new Setter(TextBlock.ForegroundProperty, (SolidColorBrush)new BrushConverter().ConvertFromString("#858585")!),
                        new Setter(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center)
                    }
                }
            });

            dataGrid.Columns.Add(new DataGridTextColumn
            {
                Header = "Target Column (Field)",
                Binding = new Binding("ColumnName"),
                Width = new DataGridLength(220),
                ElementStyle = new Style(typeof(TextBlock))
                {
                    Setters =
                    {
                        new Setter(TextBlock.ForegroundProperty, (SolidColorBrush)new BrushConverter().ConvertFromString("#4EC9B0")!),
                        new Setter(TextBlock.FontWeightProperty, FontWeights.SemiBold),
                        new Setter(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center),
                        new Setter(TextBlock.MarginProperty, new Thickness(8, 0, 8, 0)),
                        new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis)
                    }
                }
            });

            dataGrid.Columns.Add(new DataGridTextColumn
            {
                Header = " ",
                Binding = new Binding("Arrow"),
                Width = new DataGridLength(30),
                ElementStyle = new Style(typeof(TextBlock))
                {
                    Setters =
                    {
                        new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Center),
                        new Setter(TextBlock.ForegroundProperty, (SolidColorBrush)new BrushConverter().ConvertFromString("#858585")!),
                        new Setter(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center)
                    }
                }
            });

            dataGrid.Columns.Add(new DataGridTextColumn
            {
                Header = "Assigned Value / Expression",
                Binding = new Binding("ValueExpression"),
                Width = new DataGridLength(1, DataGridLengthUnitType.Star),
                ElementStyle = new Style(typeof(TextBlock))
                {
                    Setters =
                    {
                        new Setter(TextBlock.FontFamilyProperty, new FontFamily("Consolas")),
                        new Setter(TextBlock.ForegroundProperty, (SolidColorBrush)new BrushConverter().ConvertFromString("#DCDCAA")!),
                        new Setter(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center),
                        new Setter(TextBlock.MarginProperty, new Thickness(8, 0, 8, 0)),
                        new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis),
                        new Setter(FrameworkElement.ToolTipProperty, new Binding("ValueExpression"))
                    }
                }
            });

            dataGrid.Columns.Add(new DataGridTextColumn
            {
                Header = "Status",
                Binding = new Binding("Status"),
                Width = new DataGridLength(130),
                ElementStyle = new Style(typeof(TextBlock))
                {
                    Setters =
                    {
                        new Setter(TextBlock.ForegroundProperty, new Binding("StatusBrush")),
                        new Setter(TextBlock.FontWeightProperty, FontWeights.SemiBold),
                        new Setter(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center),
                        new Setter(TextBlock.MarginProperty, new Thickness(8, 0, 8, 0))
                    }
                }
            });

            dataGrid.LoadingRow += (_, e) =>
            {
                if (e.Row.Item is InsertMappingItem rowItem && rowItem.IsMismatch)
                {
                    e.Row.Background = (SolidColorBrush)new BrushConverter().ConvertFromString("#331818")!;
                }
            };

            dataGrid.MouseDoubleClick += (_, e) =>
            {
                if (dataGrid.SelectedItem is InsertMappingItem clickedItem)
                {
                    int line = clickedItem.ColumnLineNumber > 0 ? clickedItem.ColumnLineNumber : clickedItem.ValueLineNumber;
                    if (line > 0)
                    {
                        if (MainWindow.Instance?.SharedSqlEditorWebView is { } webView)
                        {
                            _ = webView.ExecuteScriptAsync($"gotoLine({line});");
                        }
                    }
                }
            };

            var view = CollectionViewSource.GetDefaultView(allItems);
            dataGrid.ItemsSource = view;

            searchBox.TextChanged += (_, _) =>
            {
                string filter = searchBox.Text.Trim();
                if (string.IsNullOrEmpty(filter))
                {
                    view.Filter = null;
                }
                else
                {
                    view.Filter = obj =>
                    {
                        if (obj is InsertMappingItem item)
                        {
                            return item.ColumnName.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                                   item.ValueExpression.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                                   item.Number.ToString().Contains(filter, StringComparison.OrdinalIgnoreCase);
                        }
                        return false;
                    };
                }
            };

            copyButton.Click += (_, _) =>
            {
                try
                {
                    var sb = new StringBuilder();
                    sb.AppendLine($"# INSERT Mapping for {tableName}");
                    sb.AppendLine($"| # | Column (Field) | Value Expression | Status |");
                    sb.AppendLine($"|---|---|---|---|");
                    foreach (var item in allItems)
                    {
                        string safeVal = item.ValueExpression.Replace("|", "\\|").Replace("\r\n", " ").Replace("\n", " ");
                        sb.AppendLine($"| {item.Number} | {item.ColumnName} | {safeVal} | {item.Status} |");
                    }
                    Clipboard.SetText(sb.ToString());
                    if (Window.GetWindow(this) is MainWindow mainWindow)
                    {
                        mainWindow.UpdateStatusText($"Mapping copied: {tableName} ({allItems.Count} items)");
                    }
                }
                catch (Exception ex)
                {
                    AppLogger.Error(ex, "Failed to copy insert mapping table");
                }
            };

            root.Children.Add(dataGrid);
            return root;
        }
    }
}

