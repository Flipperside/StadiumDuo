using System;
using System.IO;
using System.Text;
using System.IO.Compression;
using UnityEngine;

namespace StadiumDuo
{
    internal enum Op : byte
    {
        Hello = 1, World, Ready, Ping, Bye, Pose, Strokes, Seats, Economy, Command, Result,
        Progress, Structures, Machines, Rejoin, Pong, Mask, Roster
    }
    internal enum ActionId : byte { Upgrade, Tool, Fuel, Station, Key, Door, TakeModule, Equip, Stash, Litter, BotFuel, CartFuel }

    internal static class Wire
    {
        internal const int Header = 25, MaxPacket = 48 * 1024, MaxBlob = 8 * 1024 * 1024;
        internal const int Magic = 0x53445532;
        internal static byte[] Packet(Op op, ulong session, ulong nonce, uint seq, Action<BinaryWriter> payload)
        {
            using var m = new MemoryStream(128);
            using var w = new BinaryWriter(m);
            w.Write(Magic); w.Write(session); w.Write(nonce); w.Write((byte)op); w.Write(seq);
            payload?.Invoke(w);
            if (m.Length > MaxPacket) throw new InvalidDataException("Packet too large");
            return m.ToArray();
        }
        internal static void Vec(this BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        internal static float Number(this BinaryReader r, float max = 5000)
        {
            float n = r.ReadSingle();
            if (!(Math.Abs(n) <= max)) throw new InvalidDataException("Invalid coordinate");
            return n;
        }
        internal static Vector3 Vec(this BinaryReader r, float max = 5000) => new Vector3(r.Number(max), r.Number(max), r.Number(max));
        internal static string Text(this BinaryReader r, int max = 128)
        {
            string s = r.ReadString();
            if (s.Length > max) throw new InvalidDataException("Field length");
            return s;
        }
        internal static byte[] Pack(string text)
        {
            byte[] data = Encoding.UTF8.GetBytes(text);
            if (data.Length > MaxBlob * 3) throw new InvalidDataException("World too large");
            using var stream = new MemoryStream();
            using (var z = new DeflateStream(stream, System.IO.Compression.CompressionLevel.Fastest, true)) z.Write(data, 0, data.Length);
            if (stream.Length > MaxBlob) throw new InvalidDataException("Compressed world too large");
            return stream.ToArray();
        }
        internal static string Unpack(byte[] data)
        {
            using var z = new DeflateStream(new MemoryStream(data), CompressionMode.Decompress);
            using var output = new MemoryStream();
            byte[] b = new byte[16384];
            int n;
            while ((n = z.Read(b, 0, b.Length)) != 0)
            {
                if (output.Length + n > MaxBlob * 3) throw new InvalidDataException("Expanded world too large");
                output.Write(b, 0, n);
            }
            return Encoding.UTF8.GetString(output.ToArray());
        }
    }

    // Each connection reassembles its own ordered stream of compressed chunks.
    internal sealed class Transfer
    {
        byte[] buffer;
        int offset;
        Op kind;
        internal string Read(Op op, BinaryReader r)
        {
            int length = r.ReadInt32(), from = r.ReadInt32();
            if (length <= 0 || length > Wire.MaxBlob || from < 0) throw new InvalidDataException("Blob bounds");
            if (from == 0) { buffer = new byte[length]; offset = 0; kind = op; }
            int size = checked((int)(r.BaseStream.Length - r.BaseStream.Position));
            if (buffer == null || buffer.Length != length || kind != op || from != offset || size <= 0 ||
                size > length - offset || r.Read(buffer, offset, size) != size) throw new InvalidDataException("Incomplete transfer");
            offset += size;
            if (offset != length) return null;
            byte[] ready = buffer; buffer = null;
            return Wire.Unpack(ready);
        }
    }
}
