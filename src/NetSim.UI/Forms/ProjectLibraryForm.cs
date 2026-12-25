using NetSim.Core.Models;
using NetSim.Data;
using NetSim.UI.Theme;

namespace NetSim.UI.Forms;

public sealed class ProjectLibraryForm : StudioForm
{
    private readonly SqlProjectLibrary _library;
    private readonly DataGridView _grid = ThemePalette.StyleGrid(new DataGridView
    {
        Dock = DockStyle.Fill, AutoGenerateColumns = false, ReadOnly = true,
        AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
        MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
    });
    private readonly Label _status = new() { Dock = DockStyle.Top, Height = Px(60), TextAlign = ContentAlignment.MiddleLeft };
    private readonly Button _save, _open, _refresh;
    private readonly CancellationTokenSource _stop = new();
    public Project? SelectedProject { get; private set; }

    public ProjectLibraryForm(Project? current = null, SqlProjectLibrary? library = null)
    {
        _library = library ?? new();
        Text = @"SQL Express kitaplığı   •   .\SQLEXPRESS";
        StartPosition = FormStartPosition.CenterParent;
        Size = UiSize(790, 490);
        MinimumSize = UiSize(700, 360);
        Font = UiFont("Segoe UI", 10);
        BackColor = Color.White;
        Padding = Space(18, 4, 18, 10);
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Proje", DataPropertyName = nameof(ProjectVersion.Name), FillWeight = 160 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Kayıt zamanı", DataPropertyName = nameof(ProjectVersion.SavedLocal), FillWeight = 95,
            DefaultCellStyle = new() { Format = "dd.MM.yyyy HH:mm:ss" } });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Cihaz", DataPropertyName = nameof(ProjectVersion.DeviceCount), FillWeight = 40 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Sürüm", DataPropertyName = nameof(ProjectVersion.Id), FillWeight = 76 });
        _grid.CellFormatting += (_, e) =>
        {
            if (e.Value is Guid id) { e.Value = id.ToString("N")[..8]; e.FormattingApplied = true; }
        };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Px(60), Padding = Space(0, 10, 0, 0), WrapContents = false };
        _save = ThemePalette.PrimaryButton("Yeni sürüm kaydet", UiSize(202, 38), async (_, _) =>
        {
            if (current == null) return;
            await Execute(async token =>
            {
                var id = await _library.SaveAsync(current, token);
                await RefreshVersions(token);
                foreach (DataGridViewRow row in _grid.Rows)
                    if (row.DataBoundItem is ProjectVersion v && v.Id == id) _grid.CurrentCell = row.Cells[0];
                _status.Text = "Sürüm kitaplığa kaydedildi. Açık .nsim dosyası değişmedi.";
            });
        });
        _save.Visible = current != null;
        _open = ThemePalette.FlatButton("Seçili sürümü aç", UiSize(182, 38), async (_, _) =>
        {
            if (_grid.CurrentRow?.DataBoundItem is not ProjectVersion v) return;
            await Execute(async token =>
            {
                SelectedProject = await _library.LoadAsync(v.Id, token);
                if (!token.IsCancellationRequested) DialogResult = DialogResult.OK;
            });
        });
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) _open.PerformClick(); };
        _refresh = ThemePalette.FlatButton("Yenile", UiSize(100, 38), async (_, _) => await Execute(RefreshVersions));
        var close = ThemePalette.FlatButton("Kapat", UiSize(100, 38), (_, _) => Close());
        CancelButton = close;
        actions.Controls.AddRange([_save, _open, _refresh, close]);
        Controls.AddRange([_grid, actions, _status]);
        Shown += async (_, _) => await Execute(RefreshVersions);
    }

    private async Task RefreshVersions(CancellationToken token)
    {
        var versions = await _library.ListAsync(token);
        token.ThrowIfCancellationRequested();
        _grid.DataSource = versions;
        _status.Text = versions.Count == 0
            ? "Kitaplık boş. Çalışma alanından ilk sürümü kaydettiğinizde NetSimStudioDb oluşturulur."
            : $"{versions.Count} sürüm var. Açılan sürümü Ctrl+S ile dosyaya kaydedebilirsiniz.";
    }

    private async Task Execute(Func<CancellationToken, Task> action)
    {
        _save.Enabled = _open.Enabled = _refresh.Enabled = false;
        _status.Text = "Yerel SQL Express ile işlem yapılıyor…";
        var token = _stop.Token;
        try { await action(token); }
        catch (Exception) when (token.IsCancellationRequested) { }
        catch (InvalidDataException ex) { _status.Text = ex.Message; }
        catch (Exception ex) when (ex is Microsoft.Data.SqlClient.SqlException or InvalidOperationException or TimeoutException)
        {
            _status.Text = "Kitaplığa erişilemedi. SQL Express hizmetini ve Windows izinlerini kontrol edin. Dosyadan çalışabilirsiniz.";
            _status.AccessibleDescription = ex.Message;
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                _refresh.Enabled = _save.Enabled = true;
                _open.Enabled = _grid.Rows.Count > 0;
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            _stop.Cancel();
            _library.Dispose();
            _stop.Dispose();
        }
        base.Dispose(disposing);
    }
}
