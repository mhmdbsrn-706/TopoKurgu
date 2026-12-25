using NetSim.Core.Cli;
using NetSim.UI.Theme;

namespace NetSim.UI.Controls;

/// <summary>Koyu konsol + komut satırı. Yukarı/aşağı oklarla komut geçmişi. IOS CLI ve PC Command Prompt ortak kullanır.</summary>
public sealed class TerminalControl : UserControl
{
    private static readonly Font MonoFont = new("Cascadia Mono", 9.5f);
    private static readonly Color Fore = Color.FromArgb(226, 232, 240);

    private readonly RichTextBox _output = ThemePalette.ConsoleBox();
    public void FocusInput() => _input.Focus();

    private readonly TextBox _input = new() { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = ThemePalette.Nav, ForeColor = Fore, Font = MonoFont };
    private readonly Label _prompt = new() { Dock = DockStyle.Left, AutoSize = true, BackColor = ThemePalette.Nav, ForeColor = Fore, Font = MonoFont };
    private readonly List<string> _history = new();
    private readonly Func<string> _getPrompt;
    private readonly Func<string, CliResult> _execute;
    private int _historyIndex;

    public event Action<CliResult>? Executed;

    public TerminalControl(Func<string> prompt, Func<string, CliResult> execute, string banner)
    {
        _getPrompt = prompt;
        _execute = execute;
        Dock = DockStyle.Fill;
        BackColor = ThemePalette.Nav;
        Padding = Space(12, 10, 12, 8);
        _prompt.ForeColor = Color.FromArgb(103, 220, 229);

        var bar = new Panel { Dock = DockStyle.Bottom, Height = Px(26), BackColor = ThemePalette.Nav, Padding = Space(4, 5, 0, 0) };
        bar.Controls.Add(_input);
        bar.Controls.Add(_prompt);
        Controls.Add(_output);
        Controls.Add(bar);

        Append(Lang.T(banner));
        _input.KeyDown += OnKeyDown;
        _output.Click += (_, _) => _input.Focus();
        _prompt.Text = _getPrompt();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible) _input.Focus();
    }

    private void Append(string text)
    {
        _output.AppendText(text.Replace("\r\n", "\n") + "\n");
        _output.ScrollToCaret();
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Enter:
                e.SuppressKeyPress = true;
                var line = _input.Text;
                _input.Clear();
                Append(_getPrompt() + line);
                var result = _execute(line);
                if (result.Output.Length > 0) Append(result.Output);
                if (line.Trim().Length > 0) _history.Add(line);
                _historyIndex = _history.Count;
                _prompt.Text = _getPrompt();
                Executed?.Invoke(result);
                break;
            case Keys.Up when _historyIndex > 0:
                e.SuppressKeyPress = true;
                ShowHistory(--_historyIndex);
                break;
            case Keys.Down:
                e.SuppressKeyPress = true;
                if (_historyIndex < _history.Count - 1) ShowHistory(++_historyIndex);
                else { _historyIndex = _history.Count; _input.Clear(); }
                break;
        }
    }

    private void ShowHistory(int index)
    {
        _input.Text = _history[index];
        _input.SelectionStart = _input.Text.Length;
    }
}
