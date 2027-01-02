using System.Runtime.InteropServices;
using GuWorld.UI;
using UnityEngine;
using UnityEngine.UI;

namespace GuWorld.World
{
    /// <summary>
    /// The numbers on the empty map: the frames a second by themselves, or with them the processor's and the card's milliseconds,
    /// memory, how many trees and squares are loaded, and by which of the two ways (<see cref="Gaze"/>). While all of them are
    /// shown nothing holds the frames back: no cap, no waiting for the screen, no governor turning the detail down.
    /// </summary>
    public sealed class Counters : MonoBehaviour
    {
        RectTransform card;
        Text said;
        readonly FrameTiming[] timing = new FrameTiming[1];
        float sum, worst, cpu, gpu;
        int frames, timed;
        bool free;
        int sync, cap;

        public static Counters Make(Transform parent)
        {
            var (whole, face) = Paper.Card("Counters", parent, 14, 0.92f);
            var made = whole.gameObject.AddComponent<Counters>();
            made.card = whole;
            whole.TopLeft(34, 146, 330, 40);
            made.said = Paper.Words("", face.transform, 16, Paper.Ink, 0, TextAnchor.UpperLeft);
            made.said.rectTransform.Place(Vector2.zero, Vector2.one, 15, 8, 12, 9);
            made.said.lineSpacing = 1.18f;
            made.said.horizontalOverflow = HorizontalWrapMode.Overflow;
            made.Show(false);

            return made;
        }

        /// <summary>All of the numbers, not the frames alone.</summary>
        public bool Shown { get; private set; }

        public void Show(bool on)
        {
            Shown = on;
            Free(on);
            sum = worst = cpu = gpu = 0;
            frames = timed = 0;
            said.text = "…";
            card.gameObject.SetActive(on || Prefs.ShowFps);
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
            if (!Shown && !Prefs.ShowFps)
            {
                card.gameObject.SetActive(false);

                return;
            }

            if (Shown)
            {
                // The settings put their own numbers back when they are changed.
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
                FrameTimingManager.CaptureFrameTimings();

                if (FrameTimingManager.GetLatestTimings(1, timing) > 0)
                {
                    cpu += (float)timing[0].cpuMainThreadFrameTime;
                    gpu += (float)timing[0].gpuFrameTime;
                    timed++;
                }
            }

            sum += Time.unscaledDeltaTime;
            worst = Mathf.Max(worst, Time.unscaledDeltaTime);
            frames++;

            if (sum < 0.5f)
            {
                return;
            }

            var text = $"<b>{frames / sum:0}</b> кадров/с, самый долгий {worst * 1000:0} мс";

            if (Shown)
            {
                var far = FarWoods.Standing;
                text += $"\nПроцессор {Paper.Number(timed > 0 ? cpu / timed : 0)} мс, видеокарта {Paper.Number(timed > 0 ? gpu / timed : 0)} мс\n" +
                        $"Память {Memory():N0} МБ\n" +
                        $"Деревья: {Forest.TreesDrawn:N0} рядом, {far.trees:N0} вдали\n" +
                        $"Квадраты: земля {(Streamer.Instance != null ? Streamer.Instance.Standing : 0)}, лес {Forest.Squares}, трава {GrassField.Squares}\n" +
                        $"Грузится {(Gaze.Only ? "то, что перед глазами" : "весь круг")}";
            }

            said.text = text;
            card.sizeDelta = new Vector2(said.preferredWidth + 32, said.preferredHeight + 18);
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
