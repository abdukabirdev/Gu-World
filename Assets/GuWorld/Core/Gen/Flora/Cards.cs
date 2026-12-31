using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace GuWorld.Core.Gen.Flora
{
    /// <summary>
    /// The farthest shape of every tree made by hand — a few painted cards — all in one small file
    /// (Resources/Mountain/cards.bytes), so that a wood on the far slope can be put together without reading the
    /// trees' own models. Written by `Sim.dll mountain land` from Resources/Flora.
    /// </summary>
    public static class Cards
    {
        public sealed class Card
        {
            public float Height;
            /// <summary>Corners and normals by three, places on the picture by two, colours by four bytes.</summary>
            public float[] At, Normals, Uvs;
            public byte[] Colours;
            public ushort[] Faces;
            public int Count => At.Length / 3;
        }

        const string Mark = "QMC1";
        static Dictionary<string, Card> all;

        /// <summary>One file from the models' last levels of detail.</summary>
        public static byte[] Pack(IEnumerable<TreeModel> models)
        {
            using var to = new MemoryStream();

            using (var deflate = new DeflateStream(to, CompressionLevel.Optimal, true))
            using (var write = new BinaryWriter(deflate, Encoding.UTF8))
            {
                write.Write(Encoding.ASCII.GetBytes(Mark));
                var list = new List<TreeModel>(models);
                write.Write(list.Count);

                foreach (var model in list)
                {
                    write.Write(model.Name);
                    write.Write(model.Height);
                    var parts = model.Lods[model.Lods.Length - 1].Parts;
                    int corners = 0, indices = 0;

                    foreach (var part in parts)
                    {
                        corners += part.Mesh.VertexCount;
                        indices += part.Mesh.Triangles.Count;
                    }

                    write.Write((ushort)corners);
                    write.Write((ushort)indices);

                    foreach (var part in parts) foreach (var v in part.Mesh.Positions) write.Write(v);
                    foreach (var part in parts) foreach (var v in part.Mesh.Normals) write.Write(v);
                    foreach (var part in parts) foreach (var v in part.Mesh.Uvs) write.Write(v);
                    foreach (var part in parts) foreach (var v in part.Mesh.Colours) write.Write((byte)(Noise.Clamp01(v) * 255 + 0.5f));
                    var from = 0;

                    foreach (var part in parts)
                    {
                        foreach (var i in part.Mesh.Triangles)
                        {
                            write.Write((ushort)(from + i));
                        }

                        from += part.Mesh.VertexCount;
                    }
                }
            }

            return to.ToArray();
        }

        /// <summary>Reads the file (any thread).</summary>
        public static void Read(byte[] file)
        {
            var made = new Dictionary<string, Card>();
            using var read = new BinaryReader(new DeflateStream(new MemoryStream(file), CompressionMode.Decompress), Encoding.UTF8);

            if (Encoding.ASCII.GetString(read.ReadBytes(4)) != Mark)
            {
                throw new InvalidDataException("cards.bytes is not the file of the far trees");
            }

            for (var n = read.ReadInt32(); n > 0; n--)
            {
                var name = read.ReadString();
                var card = new Card { Height = read.ReadSingle() };
                int corners = read.ReadUInt16(), indices = read.ReadUInt16();
                card.At = Floats(corners * 3);
                card.Normals = Floats(corners * 3);
                card.Uvs = Floats(corners * 2);
                card.Colours = read.ReadBytes(corners * 4);
                card.Faces = new ushort[indices];

                for (var i = 0; i < indices; i++)
                {
                    card.Faces[i] = read.ReadUInt16();
                }

                made[name] = card;
            }

            all = made;

            float[] Floats(int many)
            {
                var values = new float[many];

                for (var i = 0; i < many; i++)
                {
                    values[i] = read.ReadSingle();
                }

                return values;
            }
        }

        public static int Count => all?.Count ?? 0;

        /// <summary>A model's far shape by its name; null when the file has none.</summary>
        public static Card Of(string name) => all != null && all.TryGetValue(name, out var card) ? card : null;
    }
}
