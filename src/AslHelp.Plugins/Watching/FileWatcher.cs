using LiveSplit.ComponentUtil;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace AslHelp.Plugins.Watching;

/// <summary>
///     Represents a LiveSplit <see cref="MemoryWatcher"/> of the lines that a game appends to a text file, like its log.
/// </summary>
/// <remarks>
///     <para>
///         <c>Current</c> is the last whole line and <c>Old</c> the one of the update before. <c>Changed</c> is
///         <see langword="true"/> when a line arrived, also on the 1st update. <see cref="PluginBase.Update"/> updates the watcher
///         like the watchers of <see cref="PluginBase.Watchers"/>.
///     </para>
///     <para>
///         The watcher starts at the end of the file and at its start when the file doesn't exist yet. It reads from the top again
///         when the file got shorter or the game process changed. The watcher keeps a line without its line break until the rest arrives.
///         The file is UTF-8 with or without a byte order mark and a line ends at <c>\n</c> or <c>\r\n</c>.
///     </para>
/// </remarks>
public sealed class FileWatcher : MemoryWatcher
{
    private const int BufferSize = 4096;

    private readonly byte[] _bytes = new byte[BufferSize];
    private readonly char[] _chars = new char[Encoding.UTF8.GetMaxCharCount(BufferSize)];
    private readonly Decoder _decoder = Encoding.UTF8.GetDecoder();
    private readonly FileInfo _file;
    private readonly List<string> _lines = [];
    private readonly StringBuilder _partial = new();
    private readonly TickCounter _ticks;

    private bool _atStart;
    private long _position;

    // Start before the 1st round, so the 1st update reads.
    private long _round = -1;

    /// <summary>
    ///     Initializes a new instance of the <see cref="FileWatcher"/> class.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <param name="ticks">The ticks of the plugin.</param>
    internal FileWatcher(string path, TickCounter ticks)
        : base(IntPtr.Zero)
    {
        _file = new(path);
        _position = _file.Exists ? _file.Length : 0;
        _atStart = _position == 0;
        _ticks = ticks;
        Path = path;
    }

    /// <summary>
    ///     Gets the whole lines that the file got on the latest update, in order.
    /// </summary>
    public IReadOnlyList<string> Lines => _lines;

    /// <summary>
    ///     Gets the full path of the file.
    /// </summary>
    public string Path { get; }

    /// <summary>
    ///     Checks the lines of the latest update for a text.
    /// </summary>
    /// <param name="text">The text, which matches by its exact chars.</param>
    /// <returns>
    ///     <see langword="true"/> when a line of the latest update contains <paramref name="text"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="text"/> is <see langword="null"/>.
    /// </exception>
    public bool Contains(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        foreach (string line in _lines)
        {
            if (line.Contains(text))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Reads the lines the file got since the update before.
    /// </summary>
    /// <param name="process">The game process, which the watcher doesn't use.</param>
    /// <returns>
    ///     <see langword="true"/> when a line arrived.
    /// </returns>
    public override bool Update(Process? process)
    {
        if (!_ticks.Begin(ref _round))
        {
            return false;
        }

        // Clear the lines with Changed, so an update that skips the read doesn't give the lines of the update before again.
        Changed = false;
        _lines.Clear();
        if (!Enabled || !CheckInterval())
        {
            return false;
        }

        Read();
        Old = Current;

        if (_lines.Count == 0)
        {
            return false;
        }

        Current = _lines[_lines.Count - 1];
        Changed = true;

        return true;
    }

    /// <summary>
    ///     Sets both lines to <see langword="null"/> and keeps the position in the file.
    /// </summary>
    public override void Reset()
    {
        Current = null;
        Old = null;
    }

    /// <summary>
    ///     Reads the file from the top again on the next update.
    /// </summary>
    internal void Restart()
    {
        _decoder.Reset();
        _partial.Clear();
        _position = 0;
        _atStart = true;
    }

    private void Read()
    {
        // Check the length first and open the file only when it changed, because a script updates the watcher every tick.
        _file.Refresh();
        if (!_file.Exists)
        {
            Restart();
            return;
        }

        long length = _file.Length;
        if (length == _position)
        {
            return;
        }

        if (length < _position)
        {
            Restart();
        }

        try
        {
            // Open the file for each read only, because a handle that stays open can stop the game from deleting its log.
            using FileStream stream = new(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
            stream.Position = _position;

            int read;
            while ((read = stream.Read(_bytes, 0, _bytes.Length)) > 0)
            {
                _position += read;
                Split(_decoder.GetChars(_bytes, 0, read, _chars, 0));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Try again on the next update, like for a file the game has open without sharing it.
        }
    }

    private void Split(int count)
    {
        int start = 0;

        // Skip the byte order mark that some games write at the start of a new file. Wait for the 1st char, because the
        // decoder keeps the bytes of a mark that isn't whole yet.
        if (_atStart && count > 0)
        {
            _atStart = false;
            if (_chars[0] == '﻿')
            {
                start = 1;
            }
        }

        while (start < count)
        {
            int end = Array.IndexOf(_chars, '\n', start, count - start);
            if (end < 0)
            {
                _ = _partial.Append(_chars, start, count - start);
                return;
            }

            _ = _partial.Append(_chars, start, end - start);

            int length = _partial.Length;
            if (length > 0 && _partial[length - 1] == '\r')
            {
                length--;
            }

            _lines.Add(_partial.ToString(0, length));
            _ = _partial.Clear();

            start = end + 1;
        }
    }
}
