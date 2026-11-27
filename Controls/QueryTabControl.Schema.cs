using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Data;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Forms.Integration;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;
using Microsoft.Web.WebView2.Core;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace SSMS
{
    public partial class QueryTabControl : UserControl
    {

        public async Task ShowObjectDefinitionTabAsync(string objectName, string objectType)
        {
            var schemaTab = CreateSchemaTab(objectName, objectType);
            schemaTab.Content = new Grid
            {
                Background = (SolidColorBrush)new BrushConverter().ConvertFromString("#1E1E1E")!,
                Children =
                {
                    new TextBlock
                    {
                        Text = $"Loading definition for {objectName}...",
                        Foreground = (SolidColorBrush)new BrushConverter().ConvertFromString("#A0A0A0")!,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                }
            };

            TabResults.Items.Add(schemaTab);
            TabResults.SelectedItem = schemaTab;

            string script;
            try
            {
                script = objectType.Equals("Table", StringComparison.OrdinalIgnoreCase)
                    ? await DatabaseHelper.GenerateTableCreateScriptAsync(ConnectionString, DatabaseName, objectName)
                    : await DatabaseHelper.GetObjectDefinitionAsync(ConnectionString, DatabaseName, objectName);

                if (string.IsNullOrWhiteSpace(script))
                {
                    script = $"-- Definition for {objectName} is unavailable or encrypted.";
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error(ex, $"Failed to load schema definition for '{objectName}'.");
                script = $"-- Failed to load definition for {objectName}.{Environment.NewLine}-- {ex.Message}";
            }

            schemaTab.Content = CreateSchemaTabContent(schemaTab, objectName, objectType, script);
        }

        private TabItem CreateSchemaTab(string objectName, string objectType)
        {
            var tab = new TabItem
            {
                Tag = new SchemaTabInfo(objectName, objectType),
                ToolTip = $"{objectType}: {objectName}"
            };

            var header = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            header.Children.Add(new TextBlock
            {
                Text = $"Schema: {objectName}",
                MaxWidth = 220,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            });

            var closeButton = new Button
            {
                Content = "x",
                ToolTip = "Close schema tab"
            };
            closeButton.SetResourceReference(StyleProperty, "SchemaTabCloseButton");
            closeButton.Click += (_, e) =>
            {
                e.Handled = true;
                CloseSchemaTab(tab);
            };
            header.Children.Add(closeButton);
            tab.Header = header;

            var contextMenu = new ContextMenu();
            var closeItem = new MenuItem { Header = "Close" };
            closeItem.Click += (_, _) => CloseSchemaTab(tab);
            contextMenu.Items.Add(closeItem);

            var closeAllItem = new MenuItem { Header = "Close All" };
            closeAllItem.Click += (_, _) => CloseAllSchemaTabs();
            contextMenu.Items.Add(closeAllItem);

            var colorMenu = new MenuItem { Header = "Set Color" };
            foreach (var (name, color) in new[]
            {
                ("Red", "#6A1B1B"),
                ("Green", "#1B5E20"),
                ("Blue", "#0D47A1"),
                ("Yellow", "#8D6E63"),
                ("Orange", "#D84315"),
                ("Default (Dark)", "#252526")
            })
            {
                var colorItem = new MenuItem { Header = name };
                colorItem.Click += (_, _) => tab.Background =
                    (SolidColorBrush)new BrushConverter().ConvertFromString(color)!;
                colorMenu.Items.Add(colorItem);
            }
            contextMenu.Items.Add(colorMenu);
            tab.ContextMenu = contextMenu;
            return tab;
        }

        private Button CreateSchemaActionButton(string text)
        {
            var button = new Button { Content = text };
            button.SetResourceReference(StyleProperty, "SchemaActionButton");
            return button;
        }

        private void CopySchemaToClipboard(string script, string objectName)
        {
            try
            {
                Clipboard.SetText(script);
                if (Window.GetWindow(this) is MainWindow mainWindow)
                {
                    mainWindow.UpdateStatusText($"Definition copied: {objectName}");
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error(ex, $"Failed to copy schema definition for '{objectName}'.");
                MessageBox.Show(
                    $"Failed to copy definition: {ex.Message}",
                    "Copy Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private void CloseSchemaTab(TabItem tab)
        {
            if (tab.Tag is not SchemaTabInfo)
            {
                return;
            }

            TabResults.Items.Remove(tab);
            if (TabResults.SelectedItem == null)
            {
                TabResults.SelectedIndex = 0;
            }
        }

        private void CloseAllSchemaTabs()
        {
            var schemaTabs = TabResults.Items
                .OfType<TabItem>()
                .Where(tab => tab.Tag is SchemaTabInfo)
                .ToList();

            foreach (TabItem tab in schemaTabs)
            {
                TabResults.Items.Remove(tab);
            }
            TabResults.SelectedIndex = 0;
        }

        public async Task CacheAndRefreshAutocompleteAsync(bool clearCrossDbCache = false)
        {
            if (_isDisposed) return;
            _metadataRequested = true;

            int loadVersion = Interlocked.Increment(ref _autocompleteLoadVersion);
            string targetConnectionString = ConnectionString;
            string targetDatabaseName = DatabaseName;

            using var loadingScope = MainWindow.Instance?.BeginAutocompleteLoading(targetDatabaseName);
            try
            {
                string cacheKey = $"{targetConnectionString}\u001f{targetDatabaseName}";
                var lazyMetadata = SharedMetadataCache.GetOrAdd(
                    cacheKey,
                    _ => new Lazy<Task<AutocompleteMetadata>>(
                        () => LoadAutocompleteMetadataAsync(targetConnectionString, targetDatabaseName),
                        LazyThreadSafetyMode.ExecutionAndPublication));
                AutocompleteMetadata metadata;
                try
                {
                    metadata = await lazyMetadata.Value;
                }
                catch
                {
                    SharedMetadataCache.TryRemove(cacheKey, out _);
                    throw;
                }

                if (_isDisposed ||
                    loadVersion != _autocompleteLoadVersion ||
                    !string.Equals(ConnectionString, targetConnectionString, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(DatabaseName, targetDatabaseName, StringComparison.OrdinalIgnoreCase) ||
                    (MainWindow.Instance != null && !MainWindow.Instance.IsActiveAttachedTab(this)))
                {
                    return;
                }

                var payload = new
                {
                    columns = metadata.Columns,
                    objectTypes = metadata.ObjectTypes,
                    columnDetails = metadata.ColumnDetails,
                    storedProcedures = metadata.StoredProcedures,
                    scalarFunctions = metadata.ScalarFunctions,
                    tableFunctions = metadata.TableFunctions,
                    routineParameters = metadata.RoutineParameters,
                    foreignKeys = metadata.ForeignKeys,
                    databases = metadata.Databases,
                    activeDatabase = targetDatabaseName,
                    clearCrossDbCache = clearCrossDbCache
                };
                var messageObj = new
                {
                    action = "updateMetadata",
                    payload = payload
                };
                string messagePayload = JsonSerializer.Serialize(messageObj);
                if (MainWindow.Instance?.SharedSqlEditorWebView.CoreWebView2 is { } coreWebView)
                {
                    coreWebView.PostWebMessageAsJson(messagePayload);
                }
            }
            catch (Exception ex)
            {
                string cacheKey = $"{targetConnectionString}\u001f{targetDatabaseName}";
                SharedMetadataCache.TryRemove(cacheKey, out _);
                AppLogger.Error(ex, $"Failed to load autocomplete metadata for database '{targetDatabaseName}'");
            }
        }

        private void InvalidateAutocompleteCache(string databaseName)
        {
            string cacheKey = $"{ConnectionString}\u001f{databaseName}";
            SharedMetadataCache.TryRemove(cacheKey, out _);
        }

        public async Task RefreshAutocompleteAsync(bool clearCrossDbCache = true)
        {
            InvalidateAutocompleteCache(DatabaseName);
            await CacheAndRefreshAutocompleteAsync(clearCrossDbCache);
        }

        public void RequestAutocompleteMetadata()
        {
            if (_metadataRequested || _isDisposed) return;
            _metadataRequested = true;
            _ = CacheAndRefreshAutocompleteAsync();
        }

        public async Task LoadCrossDatabaseMetadataAsync(string databaseName)
        {
            if (_isDisposed) return;

            string targetConnectionString = ConnectionString;
            using var loadingScope = MainWindow.Instance?.BeginAutocompleteLoading(databaseName);
            try
            {
                var columns = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                var objectTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                string dbConnectionString = DatabaseHelper.BuildConnectionString(targetConnectionString, databaseName);
                using var connection = new Microsoft.Data.SqlClient.SqlConnection(dbConnectionString);
                await connection.OpenAsync();
                const string query = @"
                    SELECT s.name, o.name, c.name,
                           CASE
                               WHEN o.type = 'V' THEN 'View'
                               WHEN o.type IN ('IF', 'TF') THEN 'Table-valued Function'
                               ELSE 'Table'
                           END
                    FROM sys.objects o
                    JOIN sys.schemas s ON o.schema_id = s.schema_id
                    JOIN sys.columns c ON o.object_id = c.object_id
                    WHERE o.type IN ('U', 'V', 'IF', 'TF')
                    ORDER BY s.name, o.name, c.column_id;";
                using var command = new Microsoft.Data.SqlClient.SqlCommand(query, connection);
                using var reader = await command.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    string key = $"{reader.GetString(0)}.{reader.GetString(1)}";
                    if (!columns.TryGetValue(key, out var objectColumns))
                    {
                        objectColumns = new List<string>();
                        columns[key] = objectColumns;
                    }
                    objectColumns.Add(reader.GetString(2));
                    objectTypes[key] = reader.GetString(3);
                }

                var scalarFunctions =
                    await DatabaseHelper.GetFunctionsAsync(targetConnectionString, databaseName, tableValued: false);
                var tableFunctions =
                    await DatabaseHelper.GetFunctionsAsync(targetConnectionString, databaseName, tableValued: true);

                if (_isDisposed ||
                    !string.Equals(ConnectionString, targetConnectionString, StringComparison.OrdinalIgnoreCase) ||
                    (MainWindow.Instance != null && !MainWindow.Instance.IsActiveAttachedTab(this)))
                {
                    return;
                }

                var payload = new { columns, objectTypes, scalarFunctions, tableFunctions };
                string jsonDatabase = JsonSerializer.Serialize(databaseName);
                string jsonPayload = JsonSerializer.Serialize(payload);
                if (MainWindow.Instance?.SharedSqlEditorWebView is { } webView)
                {
                    await webView.ExecuteScriptAsync(
                        $"updateDatabaseMetadata({jsonDatabase}, {jsonPayload});");
                }
            }
            catch (Exception ex)
            {
                AppLogger.Error(ex, $"Failed to load cross-database autocomplete metadata for '{databaseName}'");
            }
        }
    }
}
