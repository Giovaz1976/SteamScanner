using System.Globalization;
using System.IO;
using System.Text;
using SteamKit2;

namespace SteamScanner.Vdf;

/// <summary>
/// Reads app entries straight out of Steam's own local cache, <c>appcache\appinfo.vdf</c>, as a fallback
/// for when live PICS access isn't available. Produces the same <see cref="KeyValue"/> shape
/// (rooted at "appinfo") that <c>SteamApps.PICSGetProductInfo</c> returns, so
/// <see cref="Services.DepotSizeCalculator"/> can treat both sources identically.
/// </summary>
/// <remarks>
/// Format: magic (4 bytes) + universe (4 bytes), then for version 41 an int64 offset to a string table
/// at the end of the file; then repeated app entries (appid 0 ends the list): appid, size-of-rest,
/// then fixed metadata fields (40 bytes for version 39, 60 for 40/41 — info state, last updated, PICS
/// token, SHA-1, change number, and for 40/41 a second binary SHA-1), followed by the app's binary
/// KeyValues. Versions 39/40 store KeyValues keys as inline null-terminated strings; version 41 stores
/// them as int32 indexes into the string table. Confirmed against this machine's own appinfo.vdf
/// (magic 0x07564429 / v41) and cross-checked against several open-source readers of the same format.
/// </remarks>
public static class AppInfoCacheReader
{
    private const uint MagicV39 = 0x07564427;
    private const uint MagicV40 = 0x07564428;
    private const uint MagicV41 = 0x07564429;
    private const int MaxDepth = 64;

    /// <summary>
    /// Reads just the wanted app ids out of the cache file. Any entry that's missing, damaged, or in an
    /// unrecognized format version is simply left out of the result rather than throwing — callers treat
    /// "not found here" the same as "no local cache available".
    /// </summary>
    public static Dictionary<uint, KeyValue> ReadApps(string appInfoPath, IReadOnlyCollection<uint> wantedAppIds)
    {
        var result = new Dictionary<uint, KeyValue>();
        if (wantedAppIds.Count == 0 || !File.Exists(appInfoPath))
        {
            return result;
        }

        try
        {
            using var fs = new FileStream(appInfoPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var br = new BinaryReader(fs);

            var magic = br.ReadUInt32();
            br.ReadUInt32(); // universe; irrelevant to size calculation

            if (magic is not (MagicV39 or MagicV40 or MagicV41))
            {
                return result;
            }

            List<string>? keyTable = null;
            if (magic == MagicV41)
            {
                var tableOffset = br.ReadInt64();
                var entriesStart = fs.Position;
                if (tableOffset <= entriesStart || tableOffset >= fs.Length)
                {
                    return result;
                }

                fs.Position = tableOffset;
                keyTable = ReadStringTable(br);
                fs.Position = entriesStart;
            }

            var headerAfterSize = magic == MagicV39 ? 40 : 60;
            var remaining = new HashSet<uint>(wantedAppIds);

            while (remaining.Count > 0 && fs.Position + 8 <= fs.Length)
            {
                var appId = br.ReadUInt32();
                if (appId == 0)
                {
                    break;
                }

                var size = br.ReadUInt32();
                var next = fs.Position + size;
                if (size < headerAfterSize || next > fs.Length)
                {
                    break;
                }

                if (!remaining.Contains(appId))
                {
                    fs.Position = next;
                    continue;
                }

                fs.Position += headerAfterSize;
                var kvBytes = br.ReadBytes((int)(size - headerAfterSize));
                fs.Position = next;
                remaining.Remove(appId);

                var parsed = TryParseEntry(kvBytes, keyTable);
                if (parsed != null)
                {
                    result[appId] = parsed;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EndOfStreamException)
        {
            // Steam may be writing to the cache right now; treat it as if nothing was cached.
        }

        return result;
    }

    private static KeyValue? TryParseEntry(byte[] kvBytes, List<string>? keyTable)
    {
        try
        {
            var holder = new KeyValue();
            var pos = 0;
            ReadSiblings(kvBytes, ref pos, keyTable, holder, depth: 0);

            return holder.Children.FirstOrDefault(c => string.Equals(c.Name, "appinfo", StringComparison.OrdinalIgnoreCase))
                   ?? holder.Children.FirstOrDefault();
        }
        catch (Exception ex) when (ex is FormatException or IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static List<string> ReadStringTable(BinaryReader br)
    {
        var count = br.ReadUInt32();
        var list = new List<string>((int)Math.Min(count, 1_000_000));
        for (uint i = 0; i < count; i++)
        {
            list.Add(ReadNullTerminatedUtf8(br));
        }

        return list;
    }

    private static string ReadNullTerminatedUtf8(BinaryReader br)
    {
        var bytes = new List<byte>(32);
        byte b;
        while ((b = br.ReadByte()) != 0)
        {
            bytes.Add(b);
        }

        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    /// <summary>
    /// Reads sibling KeyValue nodes into <paramref name="parent"/>'s children until an End marker
    /// (type 8/11) or the end of the buffer. Type byte meanings match <c>SteamKit2.KeyValue</c>'s own
    /// binary format (None/String/Int32/Float32/Pointer/Color/UInt64/Int64 + two End variants).
    /// </summary>
    private static void ReadSiblings(byte[] data, ref int pos, List<string>? keyTable, KeyValue parent, int depth)
    {
        if (depth > MaxDepth)
        {
            throw new FormatException("KeyValues binario anidado demasiado profundo");
        }

        while (pos < data.Length)
        {
            var type = data[pos++];
            if (type is 8 or 11)
            {
                return;
            }

            var child = new KeyValue(ReadKey(data, ref pos, keyTable));

            switch (type)
            {
                case 0: // nested object
                    ReadSiblings(data, ref pos, keyTable, child, depth + 1);
                    break;
                case 1: // string
                    child.Value = ReadInlineString(data, ref pos);
                    break;
                case 2: // int32
                case 4: // pointer
                case 6: // color
                    RequireBytes(data, pos, 4);
                    child.Value = BitConverter.ToInt32(data, pos).ToString(CultureInfo.InvariantCulture);
                    pos += 4;
                    break;
                case 3: // float32
                    RequireBytes(data, pos, 4);
                    child.Value = BitConverter.ToSingle(data, pos).ToString(CultureInfo.InvariantCulture);
                    pos += 4;
                    break;
                case 7: // uint64
                    RequireBytes(data, pos, 8);
                    child.Value = BitConverter.ToUInt64(data, pos).ToString(CultureInfo.InvariantCulture);
                    pos += 8;
                    break;
                case 10: // int64
                    RequireBytes(data, pos, 8);
                    child.Value = BitConverter.ToInt64(data, pos).ToString(CultureInfo.InvariantCulture);
                    pos += 8;
                    break;
                default:
                    throw new FormatException($"Tipo de KeyValue binario desconocido: {type}");
            }

            parent.Children.Add(child);
        }
    }

    private static void RequireBytes(byte[] data, int pos, int count)
    {
        if (pos + count > data.Length)
        {
            throw new FormatException("KeyValues binario truncado");
        }
    }

    private static string ReadKey(byte[] data, ref int pos, List<string>? keyTable)
    {
        if (keyTable == null)
        {
            return ReadInlineString(data, ref pos);
        }

        RequireBytes(data, pos, 4);
        var index = BitConverter.ToInt32(data, pos);
        pos += 4;

        if (index < 0 || index >= keyTable.Count)
        {
            throw new FormatException($"Índice de clave {index} fuera de la tabla de cadenas");
        }

        return keyTable[index];
    }

    private static string ReadInlineString(byte[] data, ref int pos)
    {
        var end = Array.IndexOf(data, (byte)0, pos);
        if (end < 0)
        {
            throw new FormatException("Cadena de KeyValues binario sin terminar");
        }

        var s = Encoding.UTF8.GetString(data, pos, end - pos);
        pos = end + 1;
        return s;
    }
}
