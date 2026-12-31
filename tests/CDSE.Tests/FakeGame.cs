using System.Buffers.Binary;
using System.IO;
using System.Text;
using CDSE.Core.Archives;

namespace CDSE.Tests;

// A game folder with archives of made-up files, stored as given.
internal static class FakeGame
{
    public static void Write(string game, string group, IReadOnlyDictionary<string, (byte[] Data, int Size, byte Flags)> files)
    {
        string folder = Directory.CreateDirectory(Path.Combine(game, group)).FullName;
        using var chunk = new MemoryStream();
        using var directoryNames = new MemoryStream();
        using var fileNames = new MemoryStream();
        using var directories = new MemoryStream();
        using var rows = new MemoryStream();
        using var directoryRow = new BinaryWriter(directories);
        using var row = new BinaryWriter(rows);
        var extensions = files.Keys.Select(p => Path.GetExtension(p)!).Distinct().Prepend("").ToList();
        // A name without a parent, in pieces of at most 255 bytes.
        static int Name(MemoryStream names, string text)
        {
            int at = (int)names.Position;
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            names.WriteByte(0); names.WriteByte((byte)bytes.Length); names.Write(bytes);
            return at;
        }
        uint count = 0;
        foreach (var directory in files.GroupBy(f => f.Key[..f.Key.LastIndexOf('/')]))
        {
            directoryRow.Write(GameChecksum.Calculate(Encoding.UTF8.GetBytes(directory.Key)));
            directoryRow.Write(Name(directoryNames, directory.Key)); directoryRow.Write(count); directoryRow.Write((uint)directory.Count());
            foreach (var (path, (data, size, flags)) in directory)
            {
                row.Write((uint)Name(fileNames, Path.GetFileNameWithoutExtension(path))); row.Write((uint)chunk.Position); row.Write((uint)data.Length); row.Write((uint)size);
                row.Write((ushort)0); row.Write(flags); row.Write((byte)extensions.IndexOf(Path.GetExtension(path)));
                chunk.Write(data);
                count++;
            }
        }
        using var index = new MemoryStream();
        using var writer = new BinaryWriter(index);
        writer.Write(0u); writer.Write((ushort)1); writer.Write((ushort)0); writer.Write(0u);
        writer.Write(0u); writer.Write(0u); writer.Write((uint)chunk.Length);
        writer.Write((uint)directoryNames.Length); writer.Write(directoryNames.ToArray());
        writer.Write((uint)fileNames.Length); writer.Write(fileNames.ToArray());
        writer.Write((uint)(directories.Length / 16)); writer.Write(directories.ToArray());
        writer.Write(count); writer.Write(rows.ToArray());
        byte[] table = Encoding.UTF8.GetBytes(string.Join('\0', extensions) + "\0");
        writer.Write((uint)table.Length); writer.Write(table);
        byte[] bytes = index.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, GameChecksum.Calculate(bytes.AsSpan(12)));
        File.WriteAllBytes(Path.Combine(folder, "0.pamt"), bytes);
        File.WriteAllBytes(Path.Combine(folder, "0.paz"), chunk.ToArray());
    }

    // A static-info table of one record.
    public static (byte[] Header, byte[] Body) Table(int keySize, uint key, string name, byte[] fields)
    {
        byte[] number = BitConverter.GetBytes(key)[..keySize];
        byte[] body = [.. number, .. new byte[5], .. fields];
        byte[] text = Encoding.UTF8.GetBytes(name);
        return ([1, 0, .. number, .. BitConverter.GetBytes(text.Length), .. text, .. BitConverter.GetBytes(0), .. BitConverter.GetBytes(body.Length)], body);
    }
}
