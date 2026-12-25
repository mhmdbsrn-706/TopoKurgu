using NetSim.Core.Cli;
using NetSim.Core.Enums;
using NetSim.Core.Models;
using static NetSim.UI.Theme.ThemePalette;

namespace NetSim.UI.Forms;

public sealed partial class DeviceConfigForm
{
    private void BuildAcl()
    {
        var layout = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 1, AutoSize = true };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _editor.Controls.Add(layout);
        void Row(params Control[] controls)
        {
            var line = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Margin = Padding.Empty };
            line.Controls.AddRange(controls);
            layout.Controls.Add(line);
        }
        Label Caption(string text) => new() { AutoSize = true, Text = text, Margin = Space(4, 8, 6, 4) };
        ComboBox Pick(string name, int width, params string[] items)
        {
            var box = new ComboBox { AccessibleName = name, DropDownStyle = ComboBoxStyle.DropDownList, Width = Px(width) };
            box.Items.AddRange(items);
            if (items.Length > 0) box.SelectedIndex = 0;
            return box;
        }
        var lists = Pick("ACL seçimi", 165);
        var name = new TextBox { Width = Px(146), AccessibleName = "Yeni ACL", PlaceholderText = "Ad veya 1–199" };
        var status = Caption("");
        var table = StyleGrid(new DataGridView { Height = Px(163), Dock = DockStyle.Top, AccessibleName = "ACL kuralları",
            RowHeadersVisible = false, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, ReadOnly = true });
        foreach (var (key, title, width) in new[] { ("Order", "Sıra", 72), ("Action", "Karar", 81), ("Protocol", "Tür", 66),
            ("From", "Kaynak", 165), ("To", "Hedef", 165), ("Port", "Port", 64) })
            table.Columns.Add(new DataGridViewTextBoxColumn { Name = key, HeaderText = title, FillWeight = width, SortMode = DataGridViewColumnSortMode.NotSortable });
        var action = Pick("ACL kararı", 93, "permit", "deny");
        var proto = Pick("ACL protokolü", 81, "ip", "tcp", "udp", "icmp");
        TextBox Field(string key, int width, string value) => new() { AccessibleName = key, Text = value, Width = Px(width), PlaceholderText = key };
        var src = Field("Kaynak", 165, "any");
        var dst = Field("Hedef", 165, "any");
        var port = Field("Port", 68, "");
        var ports = Pick("ACL arayüzü", 205, _device.Interfaces.Where(i => i.Media is not (PortMedia.Console or PortMedia.Rs232)
            && (!_device.IsSwitch || i.Media == PortMedia.Svi)).Select(i => i.Name).ToArray());
        var direction = Pick("ACL yönü", 92, "in", "out");
        AccessList? Current() => _device.AccessLists.FirstOrDefault(a => a.Name == lists.SelectedItem as string);
        bool Standard() => int.TryParse(Current()?.Name, out int n) && n < 100;
        int Selected() => table.CurrentRow?.Index ?? -1;
        string? Bound(NetworkInterface nic) => direction.Text == "in" ? nic.AclIn : nic.AclOut;
        void Info(string message, bool error = false)
        {
            status.ForeColor = error ? Color.Firebrick : Muted;
            status.Text = message;
        }
        void BindingInfo()
        {
            if (_device.FindInterface(ports.Text) is { } nic)
                Info($"Seçili yöndeki liste • {Bound(nic) ?? "Yok"}");
        }
        void ShowRules(int index = 0)
        {
            table.Rows.Clear();
            proto.Enabled = dst.Enabled = !Standard();
            port.Enabled = !Standard() && proto.Text is "udp" or "tcp";
            if (Current() is not { } acl) return;
            foreach (var rule in acl.Entries)
                table.Rows.Add((table.Rows.Count + 1) * 10, rule.Permit ? "permit" : "deny", rule.Protocol, rule.Source, rule.Destination, rule.DstPort?.ToString() ?? "");
            if (table.Rows.Count > 0) table.CurrentCell = table[0, Math.Clamp(index, 0, table.Rows.Count - 1)];
            BindingInfo();
        }
        void RefreshLists(string? selected)
        {
            lists.Items.Clear();
            lists.Items.AddRange(_device.AccessLists.Select(a => a.Name).ToArray());
            if (lists.Items.Count > 0) lists.SelectedIndex = Math.Max(0, lists.Items.IndexOf(selected ?? ""));
            else ShowRules();
        }
        void Create()
        {
            string id = name.Text.Trim();
            if (id.Length == 0 || id.Any(c => !char.IsLetterOrDigit(c) && c is not '-' and not '_')
                || (id.All(char.IsDigit) && (!int.TryParse(id, out int n) || n is < 1 or > 199 || n.ToString() != id))
                || _device.AccessLists.Any(a => a.Name.Equals(id, StringComparison.OrdinalIgnoreCase)))
            { Info("Benzersiz bir ad veya 1–199 arasında bir sayı girin.", true); return; }
            var acl = new AccessList { Name = id };
            _device.AccessLists.Add(acl);
            name.Clear();
            RefreshLists(id);
            Commit(ConfigRenderer.AclLines(acl));
            Info(Standard() ? "Standart liste yalnız kaynak adresine bakar." : "Genişletilmiş liste oluşturuldu.");
        }
        void Delete()
        {
            if (Current() is not { } acl) return;
            if (_device.Interfaces.Any(i => new[] { i.AclIn, i.AclOut, i.NatOverloadAcl }.Contains(acl.Name, StringComparer.OrdinalIgnoreCase)))
            { Info("Önce arayüz ve NAT bağlantılarını kaldırın.", true); return; }
            if (acl.Entries.Count > 0 && Lang.Alert(this, $"{acl.Name} ve kuralları silinsin mi?", "ACL", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            _device.AccessLists.Remove(acl);
            Commit([int.TryParse(acl.Name, out _) ? $"no access-list {acl.Name}" : $"no ip access-list extended {acl.Name}"]);
            RefreshLists(null);
        }
        void Change(string operation)
        {
            if (Current() is not { } acl) { Info("Önce bir liste oluşturun.", true); return; }
            int index = Selected();
            var entries = acl.Entries;
            if (operation != "add" && (index < 0 || index >= entries.Count)) return;
            if (operation is "add" or "edit")
            {
                string line = Standard() ? $"{action.Text} {src.Text}" : $"{action.Text} {proto.Text} {src.Text} {dst.Text}";
                if (port.Enabled && port.Text.Trim().Length > 0) line += " eq " + port.Text.Trim();
                if (TerminalSession.ParseAclEntry(line.Split(' ', StringSplitOptions.RemoveEmptyEntries), 0, Standard(), out var rule) is { } error)
                { Info(error, true); return; }
                if (operation == "add") { index = entries.Count; entries.Add(rule); }
                else entries[index] = rule;
            }
            else if (operation == "remove")
            {
                if (entries.Count == 1 && int.TryParse(acl.Name, out _))
                { Info("Son numaralı kural için bağlantıyı kaldırıp listeyi silin.", true); return; }
                entries.RemoveAt(index);
            }
            else
            {
                int next = index + (operation == "up" ? -1 : 1);
                if (next < 0 || next >= entries.Count) return;
                (entries[index], entries[next]) = (entries[next], entries[index]);
                index = next;
            }
            Commit(ConfigRenderer.AclLines(acl).Prepend(int.TryParse(acl.Name, out _) ? $"no access-list {acl.Name}" : $"no ip access-list extended {acl.Name}"));
            ShowRules(index);
        }
        void Bind(bool remove)
        {
            if (Current() is not { } acl || _device.FindInterface(ports.Text) is not { } nic) { Info("Liste ve arayüz seçin.", true); return; }
            if (!remove && acl.Entries.Count == 0) { Info("Önce en az bir kural ekleyin.", true); return; }
            if (remove && !string.Equals(Bound(nic), acl.Name, StringComparison.OrdinalIgnoreCase)) { Info("Bu liste seçili yönde bağlı değil.", true); return; }
            string? id = remove ? null : acl.Name;
            if (direction.Text == "in") nic.AclIn = id; else nic.AclOut = id;
            Commit([$"interface {nic.Name}", $" {(remove ? "no " : "")}ip access-group {acl.Name} {direction.Text}"]);
            BindingInfo();
        }
        lists.SelectedIndexChanged += (_, _) => ShowRules();
        direction.SelectedIndexChanged += (_, _) => BindingInfo();
        ports.SelectedIndexChanged += (_, _) => BindingInfo();
        proto.SelectedIndexChanged += (_, _) => port.Enabled = !Standard() && proto.Text is "tcp" or "udp";
        table.SelectionChanged += (_, _) =>
        {
            int k = Selected();
            if (Current() is not { } acl || k < 0 || k >= acl.Entries.Count) return;
            var rule = acl.Entries[k];
            action.SelectedIndex = rule.Permit ? 0 : 1;
            proto.SelectedItem = rule.Protocol;
            src.Text = rule.Source;
            dst.Text = rule.Destination;
            port.Text = rule.DstPort?.ToString() ?? "";
        };
        Button Btn(string title, int width, Action click) => FlatButton(title, UiSize(width, 34), (_, _) => click());
        Row(Heading("IPv4 erişim listeleri", 13f));
        Row(lists, name, Btn("Liste oluştur", 128, Create), Btn("Listeyi sil", 105, Delete));
        Row(Caption("İlk eşleşme geçerlidir. Eşleşmeyen trafik reddedilir."));
        layout.Controls.Add(table);
        Row(Caption("Kaynak ve hedef için any, host 10.0.0.1 veya ağ ve wildcard girin."));
        Row(action, proto, src, dst, port);
        Row(PrimaryButton("Ekle", UiSize(84, 34), (_, _) => Change("add")), Btn("Güncelle", 101, () => Change("edit")),
            Btn("↑ Yukarı", 99, () => Change("up")), Btn("↓ Aşağı", 99, () => Change("down")), Btn("Kuralı sil", 115, () => Change("remove")));
        Row(ports, direction, Btn("Bağla", 99, () => Bind(false)), Btn("Ayır", 93, () => Bind(true)));
        Row(status);
        RefreshLists(null);
    }
}
