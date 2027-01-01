using System.Collections.Generic;
using System.Threading.Tasks;
using GuWorld.Core.Gen.Flora;
using UnityEngine;

namespace GuWorld.World
{
    /// <summary>
    /// The models of what is left of things: a broken bush, a torn stump, a twig, a splinter, a lump of earth (Resources/Flora,
    /// named by what they are of: `Shrub_Tall_Broken`, `Pine_Torn_Stub_1`, `Clod_Soil_2`). A file is read when it is first
    /// asked for, unpacked on a worker and handed to the engine one level a frame; until then <see cref="Get"/> answers null,
    /// and whoever asked leaves things as they are.
    /// </summary>
    public static class Remains
    {
        public sealed class Shape
        {
            public string Name;
            /// <summary>Four levels, the finest first; where the file has fewer, the last serves for the rest.</summary>
            public readonly Mesh[] Lods = new Mesh[4];
            public readonly Material[][] Materials = new Material[4][];
            /// <summary>Metres, as it was made: its height, how wide it is.</summary>
            public float Height, Width;
            public int Done;
            public bool Ready => Done >= 4;
        }

        static readonly Dictionary<string, Shape> known = new Dictionary<string, Shape>();
        static readonly List<(Shape shape, Task<TreeModel> work)> reading = new List<(Shape, Task<TreeModel>)>();

        /// <summary>How many are still being read.</summary>
        public static int Waiting => reading.Count;

        /// <summary>A model by its name; null while it is being read, or when there is none.</summary>
        public static Shape Get(string name) => Find(name) is Shape shape && shape.Ready ? shape : null;

        /// <summary>Whether there is such a model (and it is read from now on).</summary>
        public static bool Has(string name) => Find(name) != null;

        static Shape Find(string name)
        {
            if (known.TryGetValue(name, out var shape))
            {
                return shape;
            }

            var file = Resources.Load<TextAsset>("Flora/" + name);

            if (file == null)
            {
                known[name] = null;

                return null;
            }

            var bytes = file.bytes;
            Resources.UnloadAsset(file);
            known[name] = shape = new Shape { Name = name };
            reading.Add((shape, Task.Run(() => Authored.Read(bytes, Trees.WildPlum))));

            return shape;
        }

        /// <summary>A few thousand corners a frame: one level of a large model, several small ones whole.</summary>
        public static void Update()
        {
            for (var spent = 0; spent < 3000 && reading.Count > 0;)
            {
                var some = Next();

                if (some < 0)
                {
                    return;
                }

                spent += some + 200;
            }
        }

        /// <summary>Hands one level of one model to the engine; how many corners it has, -1 if none is ready.</summary>
        static int Next()
        {
            for (var i = 0; i < reading.Count; i++)
            {
                var (shape, work) = reading[i];

                if (!work.IsCompleted)
                {
                    continue;
                }

                if (work.Exception != null)
                {
                    Debug.LogError($"GU World: the model {shape.Name} could not be read: {work.Exception.InnerException?.Message}");
                    known[shape.Name] = null;
                    reading.RemoveAt(i);

                    return 0;
                }

                var model = work.Result;
                var at = shape.Done;
                var corners = 0;

                if (at > 0 && ReferenceEquals(model.Lods[at], model.Lods[at - 1]))
                {
                    shape.Lods[at] = shape.Lods[at - 1];
                    shape.Materials[at] = shape.Materials[at - 1];
                }
                else
                {
                    shape.Lods[at] = Forest.MeshOf(model.Lods[at], $"{shape.Name} LOD{at}", out var parts);
                    corners = shape.Lods[at].vertexCount;
                    shape.Materials[at] = new Material[parts.Count];

                    for (var p = 0; p < parts.Count; p++)
                    {
                        shape.Materials[at][p] = Forest.MaterialFor(Trees.WildPlum, Forest.Petals(parts[p], shape.Name));
                    }
                }

                shape.Height = model.Height;
                shape.Width = model.CrownRadius * 2;
                shape.Done++;

                if (shape.Ready)
                {
                    reading.RemoveAt(i);
                }

                return corners;
            }

            return -1;
        }
    }
}
