namespace NetSim.Core.Commands;

public interface IUndoableCommand
{
    string Name { get; }
    void Execute();
    void Undo();
}

public sealed class DelegateCommand(string name, Action execute, Action undo) : IUndoableCommand
{
    public string Name => name;
    public void Execute() => execute();
    public void Undo() => undo();
}

/// <summary>Command Pattern; en fazla <see cref="Limits.MaxUndoSteps"/> adım.</summary>
public sealed class UndoRedoManager
{
    private readonly List<IUndoableCommand> _undo = new();
    private readonly Stack<IUndoableCommand> _redo = new();

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public void Execute(IUndoableCommand command)
    {
        command.Execute();
        _undo.Add(command);
        if (_undo.Count > Limits.MaxUndoSteps) _undo.RemoveAt(0);
        _redo.Clear();
    }

    public void Undo()
    {
        if (!CanUndo) return;
        var c = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        c.Undo();
        _redo.Push(c);
    }

    public void Redo()
    {
        if (!CanRedo) return;
        var c = _redo.Pop();
        c.Execute();
        _undo.Add(c);
    }

    public void Clear() { _undo.Clear(); _redo.Clear(); }
}
