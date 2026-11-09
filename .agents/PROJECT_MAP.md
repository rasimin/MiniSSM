# Project Map - MiniSSMS

Dokumen ini dipakai sebagai peta cepat saat agent diminta mengubah fitur di project ini.

## Ringkasan

MiniSSMS adalah aplikasi desktop WPF untuk SQL Server.

- Framework: `.NET 9`, `net9.0-windows`, WPF.
- Entry UI awal: `ConnectionWindow`, lalu `MainWindow`.
- SQL client library: `Microsoft.Data.SqlClient`.
- Query history lokal: `Microsoft.Data.Sqlite`, disimpan di `%LocalAppData%\MiniSSMS\Data\query-history.db`.
- Editor SQL: Single Shared WebView2 instance dengan Monaco Editor multi-model architecture (`createTabModel`, `switchTabModel`, `disposeTabModel`). Autocomplete juga meresolusikan kolom dari alias tabel, CTE/derived table `SELECT *`, `APPLY`, dan alias table-valued function; metadata database mencakup kolom hasil table-valued function serta parameter routine.
- File host editor: `Editor\sql_editor.html`; style host ada di `Editor\sql_editor.css`; state global & registry model ada di `Editor\sql_editor_state.js`; katalog keyword/function T-SQL ada di `Editor\sql_editor_catalog.js`; helper autocomplete/parser ada di `Editor\sql_editor_autocomplete.js`; provider completion & Redgate SQL Prompt snippets (dengan prioritas utama nama tabel pada INSERT/FROM/JOIN/UPDATE, Smart Auto-JOIN suggestion `ON TableB.FK = TableA.PK`, auto-fetch definisi script objek, dan proteksi anti-duplikasi prefix schema `dbo.`/alias) ada di `Editor\sql_editor_completion.js`; hover ada di `Editor\sql_editor_hover.js`; enhanced uppercase formatter ada di `Editor\sql_editor_formatter.js`; matcher & highlighter interaktif pasangan field-value INSERT (VALUES/SELECT) ada di `Editor\sql_editor_insert_match.js`; bridge C# multi-model (`createTabModel`, `switchTabModel`, `disposeTabModel`) ada di `Editor\sql_editor_bridge.js`; bootstrap Monaco ada di `Editor\sql_editor.js`; semuanya disalin ke output lewat `SSMS.csproj`.

## File Utama

| File | Isi / tanggung jawab |
| --- | --- |
| `SSMS.csproj` | Target framework, package WebView2 dan SqlClient, aturan copy file editor `sql_editor*` dan `appsettings.json`. |
| `Properties/PublishProfiles/FolderProfile.pubxml` | Publish profile Release ke folder lokal `D:\\Publish\\SSMS`. |
| `App.xaml` | Style global WPF: scrollbar, DataGrid, DataGrid cell/header, ContextMenu, MenuItem. |
| `App.xaml.cs` | Startup aplikasi. Biasanya membuka `ConnectionWindow`, lalu `MainWindow` jika koneksi sukses. |
| `Windows\ConnectionWindow.xaml`, `Windows\ConnectionWindow.xaml.cs` | Dialog koneksi SQL Server, build connection string, test/connect, dan simpan history koneksi ke `connection_settings.json`. |
| `Windows\MainWindow.xaml`, `Windows\MainWindow.xaml.cs` | Layout utama dan orkestrasi aplikasi: compact toolbar terintegrasi title bar (dengan caption buttons `🗕 🗖 ✕` di kanan & tombol Settings di sebelah Tools), menu Tools untuk query actions dan SQL Agent Monitor, area kosong title bar yang dapat digunakan untuk memindahkan window, Object Explorer, tab query, context menu, shortcut, open/save script, dan script object. Berisi single shared instance WebView2 (`SharedSqlEditorWebView`). |
| `Controls\QueryTabControl.xaml`, `Controls\QueryTabControl.xaml.cs`, `Controls\QueryTabControl.Execution.cs`, `Controls\QueryTabControl.Mapping.cs` | Layout dan logic satu tab query: WebView2 editor, splitter, Results/Messages/Mapping tab (dengan pesan berwarna & double-click jump ke baris Monaco Editor), visualisasi **View Column Mapping** untuk membedah pasangan field-nilai statement INSERT (VALUES maupun SELECT), eksekusi query dengan **Safety Guardrail konfirmasi UPDATE/DELETE tanpa WHERE**, streaming pesan `InfoMessage` secara realtime melalui buffer/flush berkala agar ribuan output tidak membebani UI, pembatalan query asynchronous agar UI tidak hang saat `SqlCommand.Cancel()`, result grid, dan cache autocomplete metadata (termasuk Foreign Keys). |
| `Services\DatabaseHelper.cs` | Semua akses SQL Server: metadata database/object, eksekusi query, format error SQL dengan deduplikasi pesan identik, dan generate script. |
| `Services\SqlTraceService.cs` | Menjalankan legacy SQL Trace (`sp_trace_*`), memfilter database, membaca event live dari `fn_trace_gettable`, dan menghentikan trace. |
| `Utilities\SqlBatchSplitter.cs` | Memecah script pada separator `GO`/`GO n` tanpa memecah `GO` di string atau comment; dipakai semua mode eksekusi. |
| `Utilities\SchemaScriptParser.cs` | Membaca batch schema dari file SQL, mengklasifikasikan object, mendeteksi referensi sederhana, dan menyusun dependency-aware execution order. |
| `Utilities\FileDialogHelper.cs` | Utility untuk menjalankan OpenFileDialog / SaveFileDialog pada dedicated background STA thread agar tidak memblokir UI thread dan WebView2 saat navigasi folder. |
| `Models\ObjectExplorerNode.cs` | Model data `Tag` untuk node TreeView Object Explorer. |
| `Models\SqlTraceEvent.cs` | Model event query yang ditampilkan pada SQL Trace window. |
| `Models\SchemaImportModels.cs` | Model plan, batch, status hasil, dan progress untuk import schema. |
| `Services\AppLogger.cs` | Logger file sederhana untuk error global dan event penting seperti create/close tab. Log tersimpan di `logs\minissms-YYYYMMDD.log` dalam output app. |
| `Services\SchemaImportService.cs` | Analisis dan eksekusi import schema per batch dengan fase dependency, eksekusi awal satu pass, rerun manual seluruh batch gagal, lalu retry otomatis hanya untuk error dependency maksimal tiga ronde, skip `USE`/`CREATE DATABASE` dari script, optional create database baru dari koneksi `master`, cancellation, dan report. |
| `Models\AppSettings.cs` | Model serta load/save parameter aplikasi dari `appsettings.json`. |
| `Windows\SettingsWindow.xaml`, `Windows\SettingsWindow.xaml.cs` | Dialog Settings dari ikon gear di toolbar; mengatur query command timeout & opsi kustomisasi urutan toolbar. |
| `Windows\ToolbarOrderWindow.xaml`, `Windows\ToolbarOrderWindow.xaml.cs` | Dialog dark-mode custom untuk mengatur urutan item/tombol pada toolbar utama (dengan kontrol Naik/Turun/Reset & Simpan). |
| `Windows\UnsavedChangesWindow.xaml`, `Windows\UnsavedChangesWindow.xaml.cs` | Dialog dark-mode custom untuk konfirmasi Save, Don't Save, atau Cancel saat menutup query yang masih berubah. |
| `Windows\UnsafeExecutionWindow.xaml`, `Windows\UnsafeExecutionWindow.xaml.cs` | Dialog dark-mode custom (Safety Guardrail) untuk konfirmasi eksekusi query UPDATE/DELETE tanpa WHERE dengan preview snippet berkode. |
| `Models\QueryHistoryEntry.cs` | Model satu record history eksekusi beserta properti display untuk grid. |
| `Services\QueryHistoryService.cs` | Inisialisasi schema SQLite, insert history, retention maksimum 10.000 record, dan pembacaan maksimum 300 record terbaru. |
| `Windows\QueryHistoryWindow.xaml`, `Windows\QueryHistoryWindow.xaml.cs` | Window dark-mode untuk melihat query execution history, filter rentang tanggal/database/isi SQL, detail query/message, Copy Query, refresh, double-click, dan Open in New Query. |
| `Windows\SqlAgentWindow.xaml`, `Windows\SqlAgentWindow.xaml.cs` | Window dark-mode SQL Agent Monitor untuk melihat status service Agent, daftar job, auto-refresh, start/stop job, enable/disable job, serta tab Steps, Schedules, dan History/Error dari database `msdb`. |
| `Services\SqlAgentService.cs` | Akses metadata SQL Server Agent melalui `msdb`: status service, job, step, schedule, history, serta operasi start/stop dan enable/disable job. |
| `Windows\ObjectSearchWindow.xaml`, `Windows\ObjectSearchWindow.xaml.cs` | Pencarian table/view/routine/trigger/column lintas database yang dapat diakses pada satu server, lalu membuka SELECT atau definition. |
| `Windows\RenameObjectWindow.xaml`, `Windows\RenameObjectWindow.xaml.cs` | Dialog dark-mode custom untuk memasukkan nama baru objek/database dan menghasilkan script `sp_rename` atau `ALTER DATABASE` ke query tab baru. |
| `Windows\ImportExcelWindow.xaml`, `Windows\ImportExcelWindow.xaml.cs` | Dialog dark-mode custom untuk mengimpor berkas Excel (.xlsx/.xls) menjadi tabel baru di SQL Server dengan auto-deduplikasi header & SqlBulkCopy. |
| `Windows\SchemaImportWindow.xaml`, `Windows\SchemaImportWindow.xaml.cs` | Dialog frameless dark-mode yang dapat resize/maximize/minimize untuk memilih file SQL, database existing atau opsi `Create new database...`, melakukan Analyze, menjalankan import schema terurut, filter text/status/type pada Results, tombol `Rerun Failed` untuk mengulang semua batch gagal lalu otomatis hanya dependency failures, menampilkan progress/detail error dengan panel note yang dapat discroll, dan menyimpan report. |
| `Windows\SqlTraceWindow.xaml`, `Windows\SqlTraceWindow.xaml.cs` | Form warning dan monitoring real-time legacy SQL Trace/Profiler dengan header minimize/maximize/close, filter database, tombol Start/Stop, grid event query, serta panel pencarian real-time (Ctrl+F) untuk memfilter hasil trace (SQL text, database, login, event, SPID) saat status trace dihentikan (stopped). |
| `Editor\sql_editor.html` | Host ringan WebView2 untuk container Monaco, stylesheet, require.js, catalog, dan script editor. |
| `Editor\sql_editor.css` | Style host WebView2/Monaco container. |
| `Editor\sql_editor_state.js` | Konfigurasi require.js dan state global editor/metadata serta map registry `tabModels` per `tabId`. |
| `Editor\sql_editor_catalog.js` | Katalog keyword, data type, dan built-in function T-SQL untuk autocomplete. |
| `Editor\sql_editor_autocomplete.js` | Helper parsing statement aktif, alias/source query (termasuk scope CTE, derived table, wildcard `SELECT *`, table-valued function, dan proteksi reserved keywords / table hint seperti `WITH (NOLOCK)` agar tidak dianggap alias), inferensi kolom CTE dari metadata sumber, lookup kolom, pencocokan Smart Auto-JOIN (Foreign Keys & kesamaan nama kolom tanpa constraint FK), metadata lintas database, dan hover object/column info. |
| `Editor\sql_editor_completion.js` | Provider autocomplete Monaco untuk keyword, table, schema, routine, parameter, kolom, dan Smart Auto-JOIN suggestions. |
| `Editor\sql_editor_hover.js` | Provider hover Monaco, command `View Schema / Definition` untuk tabel/objek, dan command `View Column Mapping` untuk statement INSERT. |
| `Editor\sql_editor_formatter.js` | Formatter SQL dengan pengayaan Auto-Uppercase untuk T-SQL keywords, data types, dan built-in functions. |
| `Editor\sql_editor_insert_match.js` | Highlighting interaktif pasangan Kolom dan Nilai (Field-Value) pada statement INSERT (VALUES maupun SELECT) dua arah secara realtime, deteksi jumlah mismatch, indikator scrollbar overview ruler, dan hover tooltip informasi kolom & nilai. |
| `Editor\sql_editor_bridge.js` | Fungsi callable dari WPF seperti createTabModel, switchTabModel, disposeTabModel, get/set text, comment/uncomment, insert text, focus, dan update metadata. |
| `Editor\sql_editor.js` | Bootstrap Monaco: register provider, real-time **Auto-Uppercase On-Space/Enter**, document formatting provider, binding shortcut, dan event bridge ke WPF. |
| `Resources\SqlDark.xshd` | Syntax highlighting resource untuk SQL editor fallback/AvalonEdit. |
| `Assets/MiniSSMS.ico`, `Assets/MiniSSMS.png` | Icon aplikasi untuk executable dan window WPF. |

## Alur Aplikasi

1. `App.xaml.cs` membuka `ConnectionWindow`.
2. `ConnectionWindow` membuat connection string dari input user.
3. Setelah koneksi sukses, `MainWindow` dibuat dengan connection string awal.
4. `MainWindow.Window_Loaded` menginisialisasi single shared WebView2 (`InitializeSharedWebViewAsync`), memanggil `AddServerToExplorerAsync`, dan membuat tab query pertama.
5. Setiap tab query adalah instance `QueryTabControl` yang secara dinamis menempelkan single shared `SharedSqlEditorWebView` ke `EditorHostGrid` miliknya saat tab aktif.
6. Berpindah tab memanggil `switchTabModel(tabId)` di JS Monaco tanpa memuat ulang web page atau Chromium process baru.
7. Tombol Execute/F5 memanggil `QueryTabControl.ExecuteQuery()`.
8. Query dieksekusi oleh `DatabaseHelper.ExecuteQueryAsync()`, lalu hasil ditampilkan di DataGrid atau Messages.
9. Setiap query yang benar-benar dikirim ke SQL Server dicatat ke SQLite setelah selesai.
10. Menu konteks server/database dapat membuka `SqlTraceWindow`; trace dibuat di SQL Server dan dipoll setiap satu detik selama window terbuka.
11. Menu `Query Tools > Import Schema...` membuka `SchemaImportWindow` dengan konteks koneksi/database dari tab aktif atau Object Explorer. File dianalisis tanpa masuk editor, lalu batch dieksekusi melalui `SchemaImportService` berdasarkan dependency dan hasilnya dilaporkan per object.
12. Menu konteks database pada Object Explorer memiliki `Create DROP DATABASE Script`, yang membuka script ke query baru tanpa mengeksekusinya.
13. `SchemaImportWindow` memakai header drag penuh dengan tombol minimize/maximize/close, layout maximize berbasis work area, filter text/status/type, tab `Results`/`Report`, dan tombol `Rerun Failed` yang mengulang semua batch gagal sekali lalu melanjutkan retry otomatis khusus dependency failures ke tab report.
14. Tab `Report` dan file Save Report hanya berisi rekap summary; SQL batch/error detail tetap dilihat dari baris pada tab `Results`.
15. `Rerun Failed` mengulang semua batch gagal pada putaran pertama; setelah itu hanya failure yang terdeteksi sebagai dependency-related yang diulang otomatis, maksimal tiga ronde, dan berhenti saat jumlah failure tidak berkurang.
16. `SchemaImportWindow` dibuka modeless tanpa ownership WPF agar dapat berada di belakang query utama; hanya satu window import yang dapat terbuka dari MainWindow.
17. Script `DROP DATABASE` hasil Object Explorer memvalidasi database, menampilkan error jika tidak ada, dan mengembalikan result status serta waktu jika berhasil.
18. Menu `Tools > SQL Agent Monitor` membuka `SqlAgentWindow` menggunakan koneksi tab aktif, sedangkan menu konteks instance Object Explorer membukanya menggunakan koneksi instance yang diklik; memonitor status Agent, dan membaca/menjalankan operasi job melalui database `msdb`; detail job menyediakan tab Steps, Schedules, dan History.
