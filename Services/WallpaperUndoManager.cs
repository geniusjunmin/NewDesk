using System;
using System.Collections.Generic;
using System.Text.Json;
using NewDesk.Models;

namespace NewDesk.Services;

public class WallpaperUndoManager
{
    private readonly Stack<string> _undoStack = new();
    private readonly Stack<string> _redoStack = new();
    private const int MaxHistory = 50;

    public event EventHandler? StateChanged;

    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;

    public void PushSnapshot(WallpaperState wallpaper) => PushSerialized("W:" + JsonSerializer.Serialize(wallpaper));

    public void PushSnapshot(List<TextElementState> elements)
    {
        try
        {
            PushSerialized("E:" + JsonSerializer.Serialize(elements));
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("WallpaperUndoManager.PushSnapshot", ex);
        }
    }

    private void PushSerialized(string snapshot)
    {
        if (_undoStack.Count > 0 && _undoStack.Peek() == snapshot) return;
        _undoStack.Push(snapshot);
        if (_undoStack.Count > MaxHistory)
        {
            var list = new List<string>(_undoStack);
            list.RemoveAt(list.Count - 1);
            _undoStack.Clear();
            for (int index = list.Count - 1; index >= 0; index--) _undoStack.Push(list[index]);
        }
        _redoStack.Clear();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public WallpaperState? Undo(WallpaperState current)
    {
        if (!CanUndo) return null;
        try
        {
            _redoStack.Push("W:" + JsonSerializer.Serialize(current));
            string snapshot = _undoStack.Pop();
            StateChanged?.Invoke(this, EventArgs.Empty);
            return RestoreWallpaper(snapshot, current);
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("WallpaperUndoManager.UndoWallpaper", ex);
            return null;
        }
    }

    public WallpaperState? Redo(WallpaperState current)
    {
        if (!CanRedo) return null;
        try
        {
            _undoStack.Push("W:" + JsonSerializer.Serialize(current));
            string snapshot = _redoStack.Pop();
            StateChanged?.Invoke(this, EventArgs.Empty);
            return RestoreWallpaper(snapshot, current);
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("WallpaperUndoManager.RedoWallpaper", ex);
            return null;
        }
    }

    private static WallpaperState? RestoreWallpaper(string snapshot, WallpaperState current)
    {
        if (snapshot.StartsWith("W:", StringComparison.Ordinal))
            return JsonSerializer.Deserialize<WallpaperState>(snapshot[2..]);
        if (!snapshot.StartsWith("E:", StringComparison.Ordinal)) return null;
        WallpaperState restored = WallpaperEditorSession.DeepClone(current);
        restored.TextElements = JsonSerializer.Deserialize<List<TextElementState>>(snapshot[2..]) ?? [];
        return restored;
    }

    public List<TextElementState>? Undo(List<TextElementState> currentElements)
    {
        if (!CanUndo) return null;

        try
        {
            string currentSnapshot = "E:" + JsonSerializer.Serialize(currentElements);
            _redoStack.Push(currentSnapshot);

            string prevSnapshot = _undoStack.Pop();
            StateChanged?.Invoke(this, EventArgs.Empty);
            if (prevSnapshot.StartsWith("W:", StringComparison.Ordinal))
                return JsonSerializer.Deserialize<WallpaperState>(prevSnapshot[2..])?.TextElements;
            return JsonSerializer.Deserialize<List<TextElementState>>(prevSnapshot[2..]);
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("WallpaperUndoManager.Undo", ex);
            return null;
        }
    }

    public List<TextElementState>? Redo(List<TextElementState> currentElements)
    {
        if (!CanRedo) return null;

        try
        {
            string currentSnapshot = "E:" + JsonSerializer.Serialize(currentElements);
            _undoStack.Push(currentSnapshot);

            string nextSnapshot = _redoStack.Pop();
            StateChanged?.Invoke(this, EventArgs.Empty);
            if (nextSnapshot.StartsWith("W:", StringComparison.Ordinal))
                return JsonSerializer.Deserialize<WallpaperState>(nextSnapshot[2..])?.TextElements;
            return JsonSerializer.Deserialize<List<TextElementState>>(nextSnapshot[2..]);
        }
        catch (Exception ex)
        {
            AppDataPath.LogError("WallpaperUndoManager.Redo", ex);
            return null;
        }
    }

    public void Clear()
    {
        _undoStack.Clear();
        _redoStack.Clear();
        StateChanged?.Invoke(this, EventArgs.Empty);
    }
}
