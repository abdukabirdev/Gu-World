using System.Runtime.InteropServices;
using GuWorld.UI;
using UnityEngine;
using UnityEngine.UI;

namespace GuWorld.World
{
    /// <summary>
    /// The numbers in the corner of the empty map: frames a second, the processor's and the card's milliseconds, memory, how
    /// many trees and squares are loaded, and by which of the two ways (<see cref="Gaze"/>). While they are shown nothing
    /// holds the frames back: no cap, no waiting for the screen, no governor turning the detail down. None of it is saved.
    /// </summary>
    public sealed class Counters : MonoBehaviour
    {
        Text said;
        Graphic veil;
        readonly FrameTiming[] timing = new FrameTiming[1];
        float sum, worst, cpu, gpu;
        int frames, timed;
        bool free;
        int sync, cap;

        public static Counters Make(Transform canvas)
        {
            var made = canvas.gameObject.AddComponent<Counters>();
            made.veil = EmptyMap.Veil(canvas, 1, 600, 190);
            made.said = UiKit.Label("", canvas, 20, UiKit.Text, TextAnchor.UpperRight).Shadowed();
            var rect = made.said.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
            rect.anchoredPosition = new Vector2(-36, -30);
            rect.sizeDelta = new Vector2(620, 200);
            made.said.lineSpacing = 1.15f;
            made.Show(false);

            return made;
        }

        public bool Shown => said.enabled;

        public void Show(bool on)
        {
            said.enabled = veil.enabled = on;
            Free(on);
            sum = worst = cpu = gpu = 0;
            frames = timed = 0;
        }

        /// <summary>Lets the frames run as fast as they can, or puts back what held them.</summary>
        void Free(bool on)
        {
            if (on == free)
            {
                return;
            }

            free = on;
            Governor.Hold = on;

            if (on)
            {
                sync = QualitySettings.vSyncCount;
                cap = Application.targetFrameRate;
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
            }
            else
            {
                QualitySettings.vSyncCount = sync;
                Application.targetFrameRate = cap;
            }
        }

        void OnDestroy() => Free(false);

        void Update()
        {
            if (!said.enabled)
            {
                return;
            }

            // The settings page puts its own numbers back when it is closed.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            sum += Time.unscaledDeltaTime;
            worst = Mathf.Max(worst, Time.unscaledDeltaTime);
            frames++;
            FrameTimingManager.CaptureFrameTimings();

            if (FrameTimingManager.GetLatestTimings(1, timing) > 0)
            {
                cpu += (float)timing[0].cpuMainThreadFrameTime;
                gpu += (float)timing[0].gpuFrameTime;
                timed++;
            }

            if (sum < 0.5f)
            {
                return;
            }

            var far = FarWoods.Standing;
            said.text = $"Грузится: {(Gaze.Only ? "перед глазами" : "круг")}\n" +
                        $"{frames / sum:0} кадров/с · самый долгий {worst * 1000:0} мс\n" +
                        $"процессор {(timed > 0 ? cpu / timed : 0):0.0} мс · видеокарта {(timed > 0 ? gpu / timed : 0):0.0} мс\n" +
                        $"память {Memory():N0} МБ\n" +
                        $"деревья: {Forest.TreesDrawn:N0} рядом, {far.trees:N0} вдали\n" +
                        $"квадраты: земля {(Streamer.Instance != null ? Streamer.Instance.Standing : 0)}, лес {Forest.Squares}, дальний лес {far.squares}, трава {GrassField.Squares}";
            sum = worst = cpu = gpu = 0;
            frames = timed = 0;
        }

        // ------------------------------------------------------------------ Memory, as Windows counts it

        [StructLayout(LayoutKind.Sequential)]
        struct Counted
        {
            public uint Size, Faults;
            public System.UIntPtr PeakSet, Set, PeakPaged, Paged, PeakFree, Free, Page, PeakPage, Own;
        }

        [DllImport("kernel32.dll")]
        static extern System.IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", EntryPoint = "K32GetProcessMemoryInfo")]
        static extern bool GetProcessMemoryInfo(System.IntPtr process, out Counted counted, uint size);

        /// <summary>Megabytes the game holds for itself alone.</summary>
        public static long Memory()
        {
            var counted = new Counted { Size = (uint)Marshal.SizeOf(typeof(Counted)) };

            return GetProcessMemoryInfo(GetCurrentProcess(), out counted, counted.Size) ? (long)((ulong)counted.Own / (1024 * 1024)) : UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() / (1024 * 1024);
        }
    }
}
