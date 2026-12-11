using System;
using System.IO;
using System.Text;

namespace StageTourPresence
{
    /// <summary>
    /// Follows a text file that another process keeps appending to (like "tail -f"), and notices
    /// when it is replaced: Unity renames Player.log to Player-prev.log and starts a new one on launch.
    /// </summary>
    public sealed class LogTailer
    {
        readonly string _path;
        long _offset;
        DateTime _creationUtc;
        Decoder _decoder = new UTF8Encoding(false).GetDecoder();
        readonly StringBuilder _partial = new StringBuilder();
        readonly byte[] _buffer = new byte[64 * 1024];
        readonly char[] _chars = new char[64 * 1024 + 4];

        public LogTailer(string path) { _path = path; }

        public string Path => _path;

        /// <summary>Forget the position; the next read starts from the beginning of the file.</summary>
        public void Reset()
        {
            _offset = 0;
            _creationUtc = default;
            _decoder = new UTF8Encoding(false).GetDecoder();
            _partial.Clear();
        }

        /// <summary>
        /// Reads lines appended since the last call. If the file was replaced since then, calls
        /// <paramref name="onRestart"/> first and reads the new file from the beginning.
        /// </summary>
        public void ReadNewLines(Action<string> onLine, Action onRestart = null)
        {
            if (!File.Exists(_path)) return;

            var creation = File.GetCreationTimeUtc(_path);
            using (var fs = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                // A shorter file means it was replaced. (Creation time alone is not reliable: Windows
                // "tunnels" it when a file is renamed and a new one is created under the same name.)
                if (fs.Length < _offset || (_creationUtc != default && creation != _creationUtc))
                {
                    Reset();
                    onRestart?.Invoke();
                }
                _creationUtc = creation;

                fs.Seek(_offset, SeekOrigin.Begin);
                int read;
                while ((read = fs.Read(_buffer, 0, _buffer.Length)) > 0)
                {
                    _offset += read;
                    int n = _decoder.GetChars(_buffer, 0, read, _chars, 0);
                    for (int i = 0; i < n; i++)
                    {
                        char c = _chars[i];
                        if (c == '\n')
                        {
                            if (_partial.Length > 0 && _partial[_partial.Length - 1] == '\r') _partial.Length--;
                            onLine(_partial.ToString());
                            _partial.Clear();
                        }
                        else
                        {
                            _partial.Append(c);
                        }
                    }
                }
            }
        }
    }
}
