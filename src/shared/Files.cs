using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace Capsule
{
    // Small file helpers that never throw at the caller.
    public static class Files
    {
        public static readonly Encoding Utf8 = new UTF8Encoding(false);

        // The whole file as text, or null when it is missing or cannot be read right now.
        public static string ReadText(string path)
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(stream, Utf8, true))
                    return reader.ReadToEnd();
            }
            catch (Exception) { return null; }
        }

        const int SavedAttempts = 5, SavedRetryMs = 50;
        static readonly HashSet<string> unread = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // As ReadText, for a file Capsule itself saves. One that is there but can't be read is usually another program's
        // brief lock (a virus scan, say): it is tried again a few times. If it still can't be, null, and WriteAtomic then
        // keeps a copy beside it before writing over it.
        public static string ReadSaved(string path)
        {
            string text = ReadText(path);
            for (int attempt = 1; text == null && attempt < SavedAttempts && File.Exists(path); attempt++)
            {
                Thread.Sleep(SavedRetryMs);
                text = ReadText(path);
            }
            bool blind = text == null && File.Exists(path);
            lock (unread)
            {
                if (blind) unread.Add(path);
                else unread.Remove(path);
            }
            return text;
        }

        // Renames a damaged file .bad, in place of an older one.
        public static void SetAside(string path)
        {
            try
            {
                string bad = path + ".bad";
                if (File.Exists(bad)) File.Delete(bad);
                File.Move(path, bad);
            }
            catch (Exception) { }
        }

        // False while a file that was never read (see ReadSaved) can't be copied to .bad: then it isn't written over.
        static bool KeptUnread(string path)
        {
            lock (unread)
            {
                if (!unread.Contains(path)) return true;
                try { if (File.Exists(path)) File.Copy(path, path + ".bad", true); }
                catch (Exception) { return false; }
                unread.Remove(path);
                return true;
            }
        }

        // Writes UTF-8 (no BOM) to a temporary file, then swaps it in, so readers never see half a file.
        // Retries briefly if another process has the file open. Returns false if it gave up.
        public static bool WriteAtomic(string path, string text)
        {
            if (!KeptUnread(path)) return false;
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    File.WriteAllText(temp, text, Utf8);
                    if (File.Exists(path)) File.Replace(temp, path, null);
                    else File.Move(temp, path);
                    return true;
                }
                catch (IOException) { Thread.Sleep(20); }
                catch (UnauthorizedAccessException) { Thread.Sleep(20); }
            }
            try { File.Delete(temp); } catch (Exception) { }
            return false;
        }

        // The file's first line, or null when it isn't finished yet, is longer than maxBytes, or can't be read right now.
        public static string ReadFirstLine(string path, int maxBytes)
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var line = new MemoryStream())
                {
                    var buffer = new byte[16 * 1024];
                    int n;
                    while (line.Length < maxBytes && (n = stream.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        int end = Array.IndexOf(buffer, (byte)10, 0, n);
                        line.Write(buffer, 0, end < 0 ? n : end);
                        if (end >= 0) return Utf8.GetString(line.ToArray());
                    }
                    return null;
                }
            }
            catch (Exception) { return null; }
        }

        // The last maxBytes of a file as text, starting at the beginning of a line. Null if unreadable.
        public static string ReadTail(string path, int maxBytes)
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long start = Math.Max(0, stream.Length - maxBytes);
                    long from = Math.Max(0, start - 1);   // one byte early, to see whether start is a line start
                    stream.Seek(from, SeekOrigin.Begin);
                    var buffer = new byte[stream.Length - from];
                    int read = 0, n;
                    while (read < buffer.Length && (n = stream.Read(buffer, read, buffer.Length - read)) > 0) read += n;
                    string text = Utf8.GetString(buffer, 0, read);
                    if (start == 0) return text;
                    int newline = text.IndexOf('\n');
                    return newline < 0 ? "" : text.Substring(newline + 1);
                }
            }
            catch (Exception) { return null; }
        }
    }
}
