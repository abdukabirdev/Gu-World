using UnityEngine;
using UnityEngine.Rendering;

namespace GuWorld.World
{
    /// <summary>A handful of specks that are moved by hand, one by one, and drawn by the engine all at once: puffs of fog, what a whirlwind carries, hailstones.</summary>
    public sealed class Swarm
    {
        public readonly ParticleSystem.Particle[] All;
        readonly ParticleSystem system;
        readonly GameObject holder;
        public int Count;

        /// <param name="picture">Its picture, four in a square; null: a soft round spot.</param>
        /// <param name="solid">Drawn as bodies of this shape instead of pictures.</param>
        public Swarm(string name, int most, Texture2D picture, Mesh solid = null, Material wears = null)
        {
            All = new ParticleSystem.Particle[most];
            holder = new GameObject(name);
            system = holder.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = most;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0;
            main.startSize3D = solid != null;
            var emission = system.emission;
            emission.enabled = false;
            var shape = system.shape;
            shape.enabled = false;
            var renderer = holder.GetComponent<ParticleSystemRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;

            if (solid != null)
            {
                renderer.renderMode = ParticleSystemRenderMode.Mesh;
                renderer.mesh = solid;
                renderer.enableGPUInstancing = false;
                renderer.alignment = ParticleSystemRenderSpace.World;
                renderer.sharedMaterial = wears;
            }
            else
            {
                renderer.sharedMaterial = picture != null ? GuWorld.Actors.Models.Glow(Color.white, false, picture) : GuWorld.Actors.Models.Glow(Color.white, false);
                renderer.sortMode = ParticleSystemSortMode.Distance;
                // A cloud as large as the screen right before the eyes is a veil, not a wall.
                renderer.maxParticleSize = 1.6f;
            }

            if (picture != null)
            {
                var sheet = system.textureSheetAnimation;
                sheet.enabled = true;
                sheet.mode = ParticleSystemAnimationMode.Grid;
                sheet.numTilesX = sheet.numTilesY = 2;
                sheet.animation = ParticleSystemAnimationType.WholeSheet;
                sheet.startFrame = new ParticleSystem.MinMaxCurve(0, 0.999f);
                sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0);
            }

            for (var i = 0; i < most; i++)
            {
                All[i].startLifetime = 1000;
                All[i].remainingLifetime = 999;
                All[i].randomSeed = (uint)Random.Range(1, int.MaxValue);
                All[i].startColor = new Color32(255, 255, 255, 0);
                All[i].startSize = 0.01f;
            }

            system.Play();
        }

        public void Set(int i, Vector3 at, float size, Color colour, float turn = 0)
        {
            All[i].position = at;
            All[i].startSize = size;
            All[i].rotation = turn;
            All[i].startColor = colour;
            All[i].remainingLifetime = 999;
        }

        /// <summary>A body of its own length, breadth and depth.</summary>
        public void Set(int i, Vector3 at, Vector3 size, Color colour, float turn = 0)
        {
            All[i].position = at;
            All[i].startSize3D = size;
            All[i].rotation = turn;
            All[i].startColor = colour;
            All[i].remainingLifetime = 999;
        }

        public void Show() => system.SetParticles(All, Count);

        public void Close()
        {
            if (holder != null)
            {
                Object.Destroy(holder);
            }
        }
    }
}
