using NetSim.Core.Cli;
using static NetSim.UI.Theme.ThemePalette;

namespace NetSim.UI.Forms;

public sealed partial class DeviceConfigForm
{
    private void BuildRemote()
    {
        var account = _device.RemoteAccount;
        var user = new TextBox { AccessibleName = "Terminal kullanıcısı", Width = Px(250), Text = account?.User ?? "" };
        var password = new TextBox { AccessibleName = "Terminal parolası", UseSystemPasswordChar = true, Width = Px(250),
            PlaceholderText = account == null ? "Deneme parolası" : "Boş bırakırsanız değişmez" };
        var admin = new CheckBox { AutoSize = true, Text = "Yapılandırmaya izin ver", Checked = account?.CanConfigure == true };
        var status = new Label { AutoSize = true, ForeColor = Muted };
        void State()
        {
            status.Text = _device.RemoteAccount == null ? "Kapalı" :
                $"Açık • TCP 23 • {(_device.RemoteAccount.CanConfigure ? "Yönetici" : "İzleyici")}";
            password.Clear();
            _errors.Clear();
        }
        var save = PrimaryButton("Erişimi uygula", UiSize(165, 36), (_, _) =>
        {
            if (RemoteTerminal.Configure(_device, user.Text, password.Text, admin.Checked) is { } error)
            { _errors.SetError(password, Lang.T(error)); return; }
            State();
            password.PlaceholderText = "Boş bırakırsanız değişmez";
            Commit(["! " + status.Text]);
        });
        var disable = FlatButton("Erişimi kapat", UiSize(165, 36), (_, _) =>
        {
            _device.RemoteAccount = null;
            State();
            password.PlaceholderText = "Deneme parolası";
            Commit(["no remote-terminal"]);
        });
        State();
        AddSection("Uzak terminal", [("Durum", status), ("Kullanıcı", user), ("Parola", password),
            ("Yetki", admin), ("", save), ("", disable)],
            "Yalnızca bu projede çalışır. İzleyici sadece show kullanabilir. Gerçek parola girmeyin.");
    }
}
