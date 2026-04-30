using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;

namespace ClipBoard.Services;

public static class ThumbnailCache
{
    private const int Capacity = 200;
    private const int TargetWidth = 240;

    private static readonly LinkedList<string> _lru = new();
    private static readonly Dictionary<string, (LinkedListNode<string> Node, Bitmap Bmp)> _map = new();
    private static readonly object _gate = new();

    public static async Task<Bitmap?> GetAsync(string fullPath)
    {
        if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath)) return null;

        lock (_gate)
        {
            if (_map.TryGetValue(fullPath, out var entry))
            {
                _lru.Remove(entry.Node);
                _lru.AddFirst(entry.Node);
                return entry.Bmp;
            }
        }

        Bitmap? bmp = null;
        try
        {
            bmp = await Task.Run(() =>
            {
                using var fs = File.OpenRead(fullPath);
                return Bitmap.DecodeToWidth(fs, TargetWidth);
            });
        }
        catch { return null; }
        if (bmp == null) return null;

        lock (_gate)
        {
            if (_map.TryGetValue(fullPath, out var existing))
            {
                bmp.Dispose();
                _lru.Remove(existing.Node);
                _lru.AddFirst(existing.Node);
                return existing.Bmp;
            }

            var node = _lru.AddFirst(fullPath);
            _map[fullPath] = (node, bmp);

            while (_map.Count > Capacity)
            {
                var tail = _lru.Last;
                if (tail == null) break;
                _lru.RemoveLast();
                if (_map.TryGetValue(tail.Value, out var evicted))
                {
                    _map.Remove(tail.Value);
                    evicted.Bmp.Dispose();
                }
            }
            return bmp;
        }
    }

    public static void Invalidate(string fullPath)
    {
        lock (_gate)
        {
            if (_map.TryGetValue(fullPath, out var entry))
            {
                _lru.Remove(entry.Node);
                _map.Remove(fullPath);
                entry.Bmp.Dispose();
            }
        }
    }
}
