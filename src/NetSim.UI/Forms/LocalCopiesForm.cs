using NetSim.Core.Models;
using NetSim.Data;
using NetSim.UI.Theme;

namespace NetSim.UI.Forms;

public sealed class LocalCopiesForm : StudioForm
{
    private readonly LocalProjectStore _store;
    private readonly DataGridView _grid;
    private readonly Label _info;
    private readonly Button _open;
    public LocalCopy? Selection { get; private set; }
    public Project? SelectedProject { get; private set; }

    public LocalCopiesForm(LocalProjectStore store, bool recovery, Guid? projectId = null)
    {
        _store = store;
        Text = recovery ? "Kapanan oturumlardan proje kurtar" : "Önceki dosya sürümleri";
        Size = UiSize(860, 480);
        MinimumSize = UiSize(700, 360);
        StartPosition = FormStartPosition.CenterParent;
        Font = UiFont("Segoe UI", 10f);
        BackColor = Color.White;
        Padding = Space(18, 6, 18, 10);
        _info = new Label { Dock = DockStyle.Top, Height = Px(68), TextAlign = ContentAlignment.MiddleLeft };
        _grid = ThemePalette.StyleGrid(new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, RowHeadersVisible = false, MultiSelect = false,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, AutoGenerateColumns = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        });
        void Column(string name, string header, int width) => _grid.Columns.Add(
            new DataGridViewTextBoxColumn { Name = name, HeaderText = header, FillWeight = width, SortMode = DataGridViewColumnSortMode.NotSortable });
        Column("Title", "Proje", 160);
        Column("Saved", "Kayıt zamanı", 125);
        Column("Count", "Cihaz", 55);
        Column("Origin", recovery ? "Kaynak" : "Proje kimliği", 145);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Px(62), Padding = Space(0, 10, 0, 0) };
        _open = ThemePalette.PrimaryButton("Kopya olarak aç", UiSize(190, 38), (_, _) => OpenCopy());
        var cancel = ThemePalette.FlatButton("Vazgeç", UiSize(120, 38), (_, _) => DialogResult = DialogResult.Cancel);
        CancelButton = cancel;
        AcceptButton = _open;
        bar.Controls.AddRange([_open, cancel]);
        Controls.AddRange([_grid, bar, _info]);
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) OpenCopy(); };
        try
        {
            var copies = store.List(recovery, projectId);
            foreach (var item in copies)
            {
                var source = string.IsNullOrEmpty(item.Source) ? "Kaydedilmemiş" : item.Source;
                int row = _grid.Rows.Add(item.Name, item.SavedAt.ToString("dd.MM.yyyy HH:mm:ss"), item.Devices,
                    recovery ? (item.Fallback ? "Yedek kopya • " : "") + source : item.ProjectId.ToString("N")[..12]);
                _grid.Rows[row].Tag = item;
            }
            _info.Text = copies.Count == 0
                ? recovery ? "Kurtarılabilecek bir oturum bulunamadı." : "Henüz eski sürüm yok. Aynı dosyayı güncellediğinizde önceki içeriği burada saklanır."
                : (recovery ? "Otomatik kayıt bulundu. " : "Önceki sürümler en yeniden eskiye sıralanır. ") +
                  "Seçiminiz ayrı açılır. Ctrl+S ile nereye kaydedileceğini seçebilirsiniz. Asıl dosya korunur.";
        }
        catch (Exception e) when (LocalProjectStore.IsStorageError(e)) { _info.Text = e.Message; }
        _open.Enabled = _grid.Rows.Count > 0;
    }

    private void OpenCopy()
    {
        if (_grid.CurrentRow?.Tag is not LocalCopy item) return;
        try
        {
            SelectedProject = _store.Open(item);
            Selection = item;
            DialogResult = DialogResult.OK;
        }
        catch (Exception e) when (LocalProjectStore.IsStorageError(e))
        {
            _info.Text = $"Kopya açılamadı. {e.Message}";
        }
    }
}
