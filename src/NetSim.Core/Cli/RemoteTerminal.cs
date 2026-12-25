using NetSim.Core.Models;
using NetSim.Core.Simulation;
using NetSim.Core.Validation;

namespace NetSim.Core.Cli;

/// <summary>Yalnız açık projenin cihazlarına ulaşan eğitim oturumu. İşletim sistemi komutu çalıştırmaz.</summary>
public sealed class RemoteTerminal(Project project, SimulationEngine engine, Device client)
{
    private TerminalSession? _cli;
    private Device? _target;
    private TerminalAccount? _account;
    private uint _address;
    public bool Connected => _cli != null;
    public string Prompt => _cli?.Prompt ?? "Bağlı değil > ";

    public static string? Configure(Device target, string user, string password, bool admin)
    {
        user = user.Trim();
        if (!target.IsRouter || user.Length is 0 or > 48 || user.Any(c => !char.IsLetterOrDigit(c) && c is not '-' and not '_' and not '.'))
            return "Geçerli bir kullanıcı adı girin.";
        if (string.IsNullOrWhiteSpace(password) && (target.RemoteAccount?.User != user || password.Length > 0))
            return "Deneme parolası girin.";
        string hash = password.Length == 0 ? target.RemoteAccount!.PasswordHash : LabAccounts.Hash(password);
        target.RemoteAccount = new(user, hash, admin);
        return null;
    }

    public CliResult Connect(string ip, string user, string password)
    {
        Close();
        if (!project.Devices.Contains(client) || !IpMath.TryParseIpv4(ip.Trim(), out _address))
            return new("Projedeki bir IPv4 adresini girin.");
        var path = engine.TcpConnect(client, _address, 23);
        if (!path.Success) return new(path.Message, Events: path.Events);
        var target = project.Devices.FirstOrDefault(d => d.DeviceId == engine.ConnectedDevice && d.IsRouter);
        if (target?.RemoteAccount is not { } account || account.User != user.Trim()
            || !LabAccounts.Matches(password, account.PasswordHash))
            return new("Erişim reddedildi.", Events: path.Events);
        _target = target;
        _account = account;
        _cli = new(target, project, engine);
        return new($"{target.Hostname} • {(account.CanConfigure ? "Yönetici" : "İzleyici")} • Çıkış için logout", Events: path.Events);
    }

    public void Close()
    {
        _cli = null;
        _target = null;
        _account = null;
    }

    public CliResult Execute(string line)
    {
        if (_cli == null || _account == null || _target == null) return new("Oturum kapalı.");
        string word = line.Trim().Split(' ', 2)[0].ToLowerInvariant();
        if (word == "logout" || word == "exit" && _cli.Mode is CliMode.User or CliMode.Privileged)
        {
            Close();
            return new("Oturum kapatıldı.");
        }
        // Yapılandırma değişince eski oturumla komut çalıştırma. Her komutta yolu tekrar doğrula.
        var path = engine.TcpConnect(client, _address, 23);
        if (!path.Success || engine.ConnectedDevice != _target.DeviceId || !project.Devices.Contains(client)
            || !project.Devices.Contains(_target) || _target.RemoteAccount != _account)
        {
            Close();
            return new("Uzak bağlantı kesildi." + (path.Success ? "" : " " + path.Message), Events: path.Events);
        }
        if (!_account.CanConfigure && word is not ("show" or "sh"))
            return new("İzleyici yalnızca show komutlarını kullanabilir.", Events: path.Events);
        var result = _cli.Execute(line);
        if (_target.RemoteAccount != _account || word == "reload") Close();
        return result with { Events = path.Events.Concat(result.Events ?? []).ToList() };
    }
}
