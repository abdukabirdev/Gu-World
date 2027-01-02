using System.Collections.Generic;
using GuWorld.Core.Gen;
using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>
    /// With the eyes under water: one sees as far as that water lets one, clear pools twenty metres, the yellow river an arm's length;
    /// it grows darker downward, the sun plays over the bottom in a net, and overhead the face of the water is a bright round window
    /// with a mirror about it. Bubbles go up, sounds are dull.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class Depths : MonoBehaviour
    {
        const int Rings = 20, Round = 40, Specks = 90;
        static readonly int UnderId = Shader.PropertyToID("_GuUnder");

        /// <summary>The eyes are under water now.</summary>
        public static bool Under { get; private set; }
        /// <summary>So deep.</summary>
        public static float Deep { get; private set; }

        GameObject face;
        Mesh mesh;
        Material look;
        Swarm specks;
        AudioLowPassFilter dull;
        readonly Vector3[] own = new Vector3[Specks], corners = new Vector3[Rings * (Round + 1)];
        readonly float[] size = new float[Specks];
        float tilts, sight = 20, breath;
        Vector2 lean;
        Color tint = new Color(0.05f, 0.17f, 0.17f);

        public static Depths Make(Transform parent)
        {
            var made = new GameObject("Under water");
            made.transform.SetParent(parent, false);

            return made.AddComponent<Depths>();
        }

        /// <summary>How far one sees in the water of a place, and its colour.</summary>
        static (float sight, Color tint) Of(Vector3 at)
        {
            if (Massif.On && Massif.InMarsh(at.x, at.z))
            {
                return (3.4f, new Color(0.105f, 0.085f, 0.030f));
            }

            var silt = LivingField.Instance != null ? LivingField.Instance.Silt(at.x, at.z, 3) : 0;

            return (Mathf.Lerp(25, 1.9f, Mathf.Clamp01(silt * 1.4f)), Color.Lerp(new Color(0.090f, 0.320f, 0.335f), new Color(0.40f, 0.28f, 0.115f), Mathf.Clamp01(silt * 1.4f)));
        }

        void LateUpdate()
        {
            var eye = Game.Rig != null ? Game.Rig.transform.position : Vector3.zero;
            var rules = LivingField.Instance != null ? LivingField.Instance.Rules : null;
            var level = rules != null && Game.Rig != null ? rules.Water(eye.x, eye.z) : null;
            var under = level is float stands && eye.y < stands - 0.03f && eye.y > Ground.HeightAt(eye.x, eye.z) - 2;

            if (under != Under)
            {
                Under = under;
                Crosses(eye, level ?? eye.y);
            }

            if (!under)
            {
                Deep = 0;

                return;
            }

            Deep = level.Value - eye.y;
            var of = Of(eye);
            var soon = 1 - Mathf.Exp(-Time.deltaTime * 3);
            sight = Mathf.Lerp(sight, of.sight, soon);
            tint = Color.Lerp(tint, of.tint, soon);
            var lamp = RenderSettings.sun;
            var day = Mathf.Lerp(0.07f, 1, LivingFx.Day) * (lamp != null ? Mathf.Clamp(0.55f + lamp.intensity * 0.22f, 0.5f, 1.25f) : 1);
            var dark = Mathf.Exp(-Deep * 0.034f);
            var far = tint * (day * dark);
            far.a = 1;
            // The water is the air now: everything on the mountain fades into it by the engine's own fog.
            RenderSettings.fogColor = far;
            RenderSettings.fogStartDistance = -sight * 0.12f;
            RenderSettings.fogEndDistance = sight * Mathf.Lerp(0.8f, 1, dark);
            RenderSettings.ambientSkyColor = Color.Lerp(RenderSettings.ambientSkyColor, tint * 1.5f * day, 0.7f) * Mathf.Lerp(0.5f, 1, dark);
            RenderSettings.ambientEquatorColor = Color.Lerp(RenderSettings.ambientEquatorColor, tint * 1.15f * day, 0.8f) * Mathf.Lerp(0.5f, 1, dark);
            RenderSettings.ambientGroundColor = tint * (0.65f * day * dark);
            Shader.SetGlobalVector(UnderId, new Vector4(level.Value, 1, 0.030f + 0.9f / sight, Mathf.Clamp01(sight / 12)));

            Face(eye, level.Value, rules);
            Floats(eye, level.Value, day);
        }

        /// <summary>The eyes go through the face of the water, down or up.</summary>
        void Crosses(Vector3 eye, float level)
        {
            if (Under)
            {
                Build();
                (sight, tint) = Of(eye);

                for (var i = 0; i < Specks; i++)
                {
                    own[i] = eye + Random.insideUnitSphere * 9;
                }
            }
            else
            {
                Shader.SetGlobalVector(UnderId, Vector4.zero);
            }

            if (face != null)
            {
                face.SetActive(Under);
                specks.Count = 0;
                specks.Show();
            }

            if (dull == null && Game.Rig != null)
            {
                dull = Game.Rig.gameObject.AddComponent<AudioLowPassFilter>();
            }

            if (dull != null)
            {
                dull.cutoffFrequency = Under ? 620 : 22000;
                dull.enabled = Under;
            }

            if (Time.timeSinceLevelLoad > 2)
            {
                Sound.AudioDirector.Play("step_water", eye, 0.7f, 0.25f);
            }

            for (var i = 0; i < 26; i++)
            {
                var out_ = Random.insideUnitSphere;
                Shots.Droplet(new Vector3(eye.x + out_.x * 0.5f, level + 0.03f, eye.z + out_.z * 0.5f), out_ * 1.5f + Vector3.up * Random.Range(0.6f, 2), Random.Range(0.02f, 0.06f), Random.Range(0.3f, 0.6f));
            }
        }

        void Build()
        {
            if (face != null)
            {
                return;
            }

            var faces = new List<int>();

            for (var j = 0; j < Rings - 1; j++)
            {
                for (var i = 0; i < Round; i++)
                {
                    var v = j * (Round + 1) + i;
                    faces.AddRange(new[] { v, v + 1, v + Round + 1, v + 1, v + Round + 2, v + Round + 1 });
                }
            }

            mesh = new Mesh { name = "The water's face from below" };
            mesh.MarkDynamic();
            mesh.SetVertices(corners);
            mesh.SetTriangles(faces, 0);
            look = new Material(Resources.Load<Shader>("Shaders/Under")) { name = "Water from below" };
            face = new GameObject("Water from below");
            face.transform.SetParent(transform, false);
            face.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = face.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = look;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            specks = new Swarm("Specks in the water", Specks, null);

            for (var i = 0; i < Specks; i++)
            {
                size[i] = Random.Range(0.008f, 0.022f) * (i % 9 == 0 ? 2.4f : 1);
            }
        }

        /// <summary>It lies as the river does, a little aslant: told by its height two or three steps off.</summary>
        void Face(Vector3 eye, float level, GuWorld.Core.Living.LivingWorld rules)
        {
            tilts -= Time.deltaTime;

            if (tilts <= 0)
            {
                tilts = 0.25f;
                var east = rules.Water(eye.x + 3, eye.z) is float e ? (e - level) / 3 : rules.Water(eye.x - 3, eye.z) is float w ? (level - w) / 3 : 0;
                var north = rules.Water(eye.x, eye.z + 3) is float n ? (n - level) / 3 : rules.Water(eye.x, eye.z - 3) is float s ? (level - s) / 3 : 0;
                lean = Vector2.Lerp(lean, new Vector2(Mathf.Clamp(east, -0.2f, 0.2f), Mathf.Clamp(north, -0.2f, 0.2f)), 0.5f);
            }

            for (var j = 0; j < Rings; j++)
            {
                var far = 0.3f * (Mathf.Pow(1.36f, j) - 1);

                for (var i = 0; i <= Round; i++)
                {
                    var a = i * Mathf.PI * 2 / Round;
                    float x = Mathf.Cos(a) * far, z = Mathf.Sin(a) * far;
                    corners[j * (Round + 1) + i] = new Vector3(x, x * lean.x + z * lean.y, z);
                }
            }

            face.transform.position = new Vector3(eye.x, level, eye.z);
            mesh.SetVertices(corners);
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(400, 60, 400));
        }

        /// <summary>Specks hang in it and show that one moves; from time to time a breath goes up in bubbles.</summary>
        void Floats(Vector3 eye, float level, float day)
        {
            var reach = Mathf.Min(9, sight * 0.8f);
            specks.Count = Specks;

            for (var i = 0; i < Specks; i++)
            {
                var to = own[i] - eye;

                if (to.sqrMagnitude > reach * reach)
                {
                    own[i] = eye + Random.onUnitSphere * (reach * Random.Range(0.5f, 0.98f));
                }

                own[i] += new Vector3(Mathf.Sin(Time.time * 0.6f + i), Mathf.Cos(Time.time * 0.5f + i * 1.7f) * 0.6f, Mathf.Cos(Time.time * 0.7f + i * 2.1f)) * (0.05f * Time.deltaTime);
                var clear = Mathf.Clamp01(1 - to.magnitude / reach) * (own[i].y < level - 0.05f ? 1 : 0);
                specks.Set(i, own[i], size[i], new Color(0.75f * day, 0.82f * day, 0.78f * day, 0.45f * clear));
            }

            specks.Show();
            breath -= Time.deltaTime;

            if (breath > 0)
            {
                return;
            }

            breath = Random.Range(2.2f, 4);
            var mouth = eye + Game.Rig.transform.forward * 0.35f - Vector3.up * 0.25f;

            for (var i = 0; i < 9; i++)
            {
                StartCoroutine(Bubble(mouth + Random.insideUnitSphere * 0.08f, level, i * 0.05f, Random.Range(0.012f, 0.045f)));
            }
        }

        System.Collections.IEnumerator Bubble(Vector3 at, float level, float waits, float size)
        {
            yield return new WaitForSeconds(waits);
            var since = Random.value * 9;

            while (at.y < level - 0.02f && Under)
            {
                at += new Vector3(Mathf.Sin(since * 9) * 0.25f, 0.9f + size * 12, Mathf.Cos(since * 8) * 0.25f) * Time.deltaTime;
                since += Time.deltaTime;
                Shots.Spark(at, Vector3.up * 0.2f, size, 0.05f, new Color(0.55f, 0.75f, 0.78f, 0.6f));

                yield return null;
            }
        }

        void OnDestroy()
        {
            Under = false;
            Deep = 0;
            Shader.SetGlobalVector(UnderId, Vector4.zero);
            specks?.Close();
        }
    }
}
