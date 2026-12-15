using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Gomies.Feedback.Data;
using UnityEngine;

namespace Gomies.Feedback
{
    /// <summary>
    /// Fabrique les AudioClip : rendu des recettes procédurales sur un thread
    /// de fond (≈ 1 s de musique par ms), puis AudioClip.Create sur le thread
    /// principal. Un son remplacé dans FeedbackLibrary n'est pas généré.
    /// </summary>
    public sealed class ClipBank
    {
        readonly Dictionary<int, AudioClip> _sfx = new Dictionary<int, AudioClip>();
        readonly Dictionary<MusicTrack, AudioClip> _music = new Dictionary<MusicTrack, AudioClip>();
        readonly List<AudioClip> _generated = new List<AudioClip>();

        public bool Ready { get; private set; }

        static int Key(SfxId id, int variant) => ((int)id << 8) | (variant & 0xFF);

        public AudioClip Get(SfxId id, int variant = 0) =>
            _sfx.TryGetValue(Key(id, variant), out var c) ? c : null;

        public AudioClip Music(MusicTrack t) => _music.TryGetValue(t, out var c) ? c : null;

        struct Pending
        {
            public string Name;
            public int Key;
            public MusicTrack Track;
            public int Rate;
            public Func<float[]> Render;
            public float[] Data;
        }

        public async Task BuildAsync(FeedbackLibrary lib)
        {
            var jobs = new List<Pending>();
            foreach (var id in SfxRecipes.All)
            {
                for (int v = 0; v < SfxRecipes.Variants(id); v++)
                {
                    var over = lib.FindOverride(id, v);
                    if (over != null) { _sfx[Key(id, v)] = over; continue; }
                    SfxId cid = id; int cv = v; int rate = lib.sfxSampleRate;
                    jobs.Add(new Pending { Name = $"sfx_{id}_{v}", Key = Key(id, v), Rate = rate,
                                           Render = () => SfxRecipes.Render(cid, cv, rate) });
                }
            }
            AddMusic(jobs, lib, MusicTrack.Menu, lib.menuMusic);
            AddMusic(jobs, lib, MusicTrack.Match, lib.matchMusic);

            var arr = jobs.ToArray();
#if UNITY_WEBGL && !UNITY_EDITOR
            for (int i = 0; i < arr.Length; i++) arr[i].Data = arr[i].Render(); // pas de threads en WebGL
            await Task.CompletedTask;
#else
            await Task.Run(() =>
            {
                Parallel.For(0, arr.Length, i => arr[i].Data = arr[i].Render());
            });
#endif
            // retour sur le thread principal (UnitySynchronizationContext)
            foreach (var p in arr)
            {
                var clip = AudioClip.Create(p.Name, p.Data.Length, 1, p.Rate, false);
                clip.SetData(p.Data, 0);
                _generated.Add(clip);
                if (p.Track != MusicTrack.None) _music[p.Track] = clip;
                else _sfx[p.Key] = clip;
            }
            Ready = true;
        }

        void AddMusic(List<Pending> jobs, FeedbackLibrary lib, MusicTrack t, AudioClip over)
        {
            if (over != null) { _music[t] = over; return; }
            int rate = lib.musicSampleRate;
            jobs.Add(new Pending { Name = $"music_{t}", Track = t, Rate = rate, Render = () => MusicComposer.Render(t, rate) });
        }

        public void Dispose()
        {
            // seuls les clips générés sont détruits ; les remplacements sont des assets du projet
            foreach (var c in _generated) if (c != null) UnityEngine.Object.Destroy(c);
            _generated.Clear();
            _sfx.Clear();
            _music.Clear();
            Ready = false;
        }
    }
}
