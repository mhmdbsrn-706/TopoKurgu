using NetSim.Core.Assessment;
using NetSim.Core.Enums;
using NetSim.Core.Models;
using NetSim.Data;
using NetSim.Data.Serialization;
using static NetSim.UI.Theme.ThemePalette;

namespace NetSim.UI.Forms;

public sealed class AssignmentForm : StudioForm
{
    public AssignmentForm(Project project)
    {
        Text = "Ödev ve değerlendirme kuralları";
        Size = UiSize(1110, 745);
        MinimumSize = UiSize(920, 595);
        Font = UiFont("Segoe UI", 9.5f);
        BackColor = Color.White;
        Padding = Space(18, 12, 18, 8);
        StartPosition = FormStartPosition.CenterParent;
        var rules = project.AssessmentRules.ToList();
        var table = StyleGrid(new DataGridView
        {
            Dock = DockStyle.Fill, MultiSelect = false, RowHeadersVisible = false, ReadOnly = true,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            AllowUserToAddRows = false, AllowUserToDeleteRows = false, AccessibleName = "Ödev kuralları"
        });
        foreach (var (caption, width) in new[] { ("Kural", 230), ("Cihaz", 88), ("Puan", 62) })
            table.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = caption, FillWeight = width, SortMode = DataGridViewColumnSortMode.NotSortable });
        var title = new TextBox { AccessibleName = "Ödev başlığı", Width = Px(360), Text = project.ProjectName, Margin = Space(12, 6, 12, 0) };
        var total = Heading("", 12);
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = Px(60) };
        top.Controls.AddRange([Heading("Ödev başlığı", 13), title, total]);
        var status = new Label { Dock = DockStyle.Bottom, Height = Px(50), ForeColor = Muted, TextAlign = ContentAlignment.MiddleLeft };
        var sheet = new Panel { Dock = DockStyle.Right, Width = Px(492), AutoScroll = true, Padding = Space(12, 0, 0, 0) };
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = Space(0, 4, 0, 6) };
        ComboBox SelectBox(string label) => new() { AccessibleName = label, DropDownStyle = ComboBoxStyle.DropDownList, Width = Px(248) };
        TextBox Field(string label) => new() { AccessibleName = label, Width = Px(268) };
        var description = Field("Kural açıklaması");
        var category = Field("Kategori");
        var hint = Field("İpucu");
        var target = SelectBox("Kural cihazı");
        var port = SelectBox("Kural arayüzü");
        var op = SelectBox("Denetim");
        var value = Field("Değer");
        var expected = Field("Beklenen");
        var score = new NumericUpDown { AccessibleName = "Kural puanı", Minimum = 1, Maximum = 100, Value = 10 };
        var severity = SelectBox("Önem");
        severity.FormattingEnabled = op.FormattingEnabled = true;
        severity.Format += (_, e) => e.Value = e.ListItem switch
        {
            Severity.Critical => "Kritik", Severity.High => "Yüksek", Severity.Medium => "Orta", _ => "Bilgi"
        };
        op.Format += (_, e) => e.Value = e.ListItem switch
        {
            RuleOperator.LinkUp => "Bağlantı durumu", RuleOperator.IpEquals => "IPv4 adresi",
            RuleOperator.InSubnet => "Alt ağ üyeliği", RuleOperator.HasRoute => "Yönlendirme tablosu",
            RuleOperator.ServiceEnabled => "Etkin servis", RuleOperator.PingReachable => "IPv4 ping",
            RuleOperator.DnsResolves => "DNS çözümleme", RuleOperator.VlanAssigned => "Erişim VLAN'ı",
            RuleOperator.TcpReachable => "TCP portuna erişim", RuleOperator.AclBlocks => "ACL engeli",
            RuleOperator.TrunkNative => "Trunk ve native VLAN", RuleOperator.DhcpRelay => "DHCP aktarımı",
            RuleOperator.DhcpLease => "DHCP kirası", RuleOperator.Ipv6Equals => "IPv6 adresi",
            RuleOperator.Ping6Reachable => "IPv6 ping", RuleOperator.OspfArea => "OSPF alanı",
            _ => e.ListItem?.ToString() ?? ""
        };
        severity.DataSource = Enum.GetValues<Severity>();
        op.DataSource = Enum.GetValues<RuleOperator>();
        target.Items.AddRange(project.Devices.Select(d => d.Hostname).ToArray());
        void PortOptions()
        {
            port.Items.Clear();
            if (project.FindDevice(target.Text) is { } device)
                port.Items.AddRange(device.Interfaces.Where(i => i.Media is not (PortMedia.Rs232 or PortMedia.Console)).Select(i => i.Name).ToArray());
            if (port.Items.Count > 0) port.SelectedIndex = 0;
        }
        target.SelectedIndexChanged += (_, _) => PortOptions();
        if (target.Items.Count > 0) target.SelectedIndex = 0;
        void Options()
        {
            if (op.SelectedItem is not RuleOperator kind) return;
            port.Enabled = Assignments.NeedsPort(kind);
            value.Enabled = kind != RuleOperator.LinkUp;
            (value.PlaceholderText, expected.PlaceholderText) = kind switch
            {
                RuleOperator.HasRoute => ("Ağ / önek", "Static, Rip, Ospf veya boş"),
                RuleOperator.InSubnet => ("192.168.1.0/24", ""),
                RuleOperator.DhcpLease => ("Ağ / önek", "DHCP sunucusunun adı"),
                RuleOperator.ServiceEnabled => ("HTTP, DHCP, DNS, FTP…", ""),
                RuleOperator.PingReachable => ("Cihaz, alan adı veya IPv4", "TTL veya boş"),
                RuleOperator.Ping6Reachable => ("Cihaz veya IPv6", ""),
                RuleOperator.DnsResolves => ("Alan adı", "IPv4 veya boş"),
                RuleOperator.VlanAssigned => ("VLAN numarası", ""),
                RuleOperator.OspfArea => ("Alan numarası", ""),
                RuleOperator.TrunkNative => ("Native VLAN", "İzinli VLAN'lar veya boş"),
                RuleOperator.TcpReachable or RuleOperator.AclBlocks => ("Hedef cihaz veya IP", "TCP portu"),
                RuleOperator.Ipv6Equals => ("IPv6 adresi / önek", "Ağ geçidi veya boş"),
                RuleOperator.LinkUp => ("", ""),
                _ => ("IPv4 adresi", "")
            };
            expected.Enabled = expected.PlaceholderText.Length > 0;
        }
        op.SelectedIndexChanged += (_, _) => Options();
        void Edit(AssessmentRule rule)
        {
            description.Text = rule.Description;
            category.Text = rule.Category;
            op.SelectedItem = rule.Operator;
            Options();
            target.SelectedIndex = target.Items.IndexOf(rule.TargetHostname);
            PortOptions();
            if (rule.Port != null) port.SelectedIndex = port.Items.IndexOf(rule.Port);
            value.Text = rule.Value ?? "";
            expected.Text = rule.Expected ?? "";
            score.Value = Math.Clamp(rule.Points, 1, 100);
            severity.SelectedItem = rule.Severity;
            hint.Text = rule.RemediationHint;
        }
        int Index() => table.CurrentRow?.Index ?? -1;
        void RefreshRows(int index)
        {
            table.Rows.Clear();
            foreach (var item in rules) table.Rows.Add(item.Description, item.TargetHostname, item.Points);
            if (rules.Count > 0)
            {
                int selected = Math.Clamp(index, 0, rules.Count - 1);
                table.CurrentCell = table[0, selected];
                Edit(rules[selected]);
            }
            else Edit(new AssessmentRule { TargetHostname = target.Items.Count == 0 ? "" : target.Items[0]!.ToString()! });
            long sum = rules.Sum(r => (long)r.Points);
            total.Text = $"{rules.Count} kural   •   {sum} / 100 puan";
            total.ForeColor = sum == 100 ? LinkUp : LinkWarn;
            status.Text = "Kural alanlarını değiştirdikten sonra Güncelle veya Kural ekle düğmesini kullanın.";
        }
        table.SelectionChanged += (_, _) => { int i = Index(); if (i >= 0 && i < rules.Count) Edit(rules[i]); };
        void Change(bool add)
        {
            int index = Index();
            if (!add && index < 0) return;
            var rule = new AssessmentRule
            {
                RuleId = add ? Guid.NewGuid() : rules[index].RuleId, Description = description.Text.Trim(),
                TargetHostname = target.Text, Port = port.Enabled ? port.Text : null, Operator = (RuleOperator)op.SelectedItem!,
                Value = value.Enabled ? value.Text.Trim() : null,
                Expected = expected.Enabled && expected.Text.Trim().Length > 0 ? expected.Text.Trim() : null,
                Points = (int)score.Value, Severity = (Severity)severity.SelectedItem!, Category = Blank(category.Text) ?? "Genel",
                RemediationHint = hint.Text.Trim()
            };
            if (Assignments.Validate(project, rule) is { } error) { status.Text = error; return; }
            if (add) { index = rules.Count; rules.Add(rule); } else rules[index] = rule;
            RefreshRows(index);
        }
        bool Valid()
        {
            if (string.IsNullOrWhiteSpace(title.Text)) { status.Text = "Ödev başlığını girin."; return false; }
            if (Assignments.Check(project, rules) is { } error) { status.Text = error; return false; }
            return true;
        }
        void ExportStudent()
        {
            if (!Valid()) return;
            using var dlg = new SaveFileDialog { Filter = "TopoKurgu (*.nsim)|*.nsim", FileName = "Ogrenci.nsim" };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            if (File.Exists(dlg.FileName)) { status.Text = "Öğrenci kopyası için kullanılmayan bir dosya adı seçin."; return; }
            try
            {
                var copy = NsimJsonSerializer.StudentCopy(project, title.Text, rules);
                NsimJsonSerializer.Save(copy, dlg.FileName);
                status.Text = "Bağımsız öğrenci kopyası kaydedildi. Açık proje değişmedi.";
            }
            catch (Exception ex) when (LocalProjectStore.IsStorageError(ex)) { status.Text = ex.Message; }
        }
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        actions.Controls.AddRange([
            PrimaryButton("Kural ekle", UiSize(117, 35), (_, _) => Change(true)),
            FlatButton("Güncelle", UiSize(106, 35), (_, _) => Change(false))]);
        sheet.Controls.Add(FieldTable("Kural düzenleyici", [
            ("Açıklama", description), ("Kategori", category), ("Denetim", op), ("Cihaz", target), ("Arayüz", port),
            ("Değer", value), ("Beklenen", expected), ("Puan", score), ("Önem", severity), ("İpucu", hint), ("", actions)]));
        var cancel = FlatButton("Vazgeç", UiSize(100, 38), (_, _) => DialogResult = DialogResult.Cancel);
        CancelButton = cancel;
        bottom.Controls.AddRange([
            PrimaryButton("Ödevi uygula", UiSize(150, 38), (_, _) =>
            {
                if (!Valid()) return;
                project.ProjectName = title.Text.Trim();
                project.AssessmentRules = rules;
                DialogResult = DialogResult.OK;
            }),
            FlatButton("Öğrenci kopyası…", UiSize(190, 38), (_, _) => ExportStudent()),
            FlatButton("Kuralı sil", UiSize(110, 38), (_, _) =>
            {
                int i = Index();
                if (i >= 0) { rules.RemoveAt(i); RefreshRows(i); }
            }), cancel]);
        Controls.AddRange([table, sheet, status, bottom, top]);
        Shown += (_, _) => RefreshRows(0);
    }
}
