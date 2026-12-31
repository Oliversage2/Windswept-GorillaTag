using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

namespace CanyonWindswept
{
    [BepInPlugin("com.community.canyonwindswept", "Canyon Windswept", "1.1.0")]
    public class Plugin : BaseUnityPlugin
    {
        class Speaker
        {
            public AudioSource Original;
            public AudioSource Ours;
            public float BaseVolume;
            public bool Silenced;
        }

        readonly List<Speaker> speakers = new List<Speaker>();
        ConfigEntry<float> volume, fadeOut, fadeIn, quietDelay;
        ConfigEntry<string> keyword;
        ConfigEntry<bool> overrideCook;
        AudioClip clip;
        bool showMenu;
        Rect menuRect = new Rect(20f, 20f, 320f, 130f);
        float gain, quietTime, scanTimer;
        bool dumped;

        void Awake()
        {
            volume = Config.Bind("Audio", "Volume", 0.7f, "Multiplier on the Canyon speaker volume (0 to 1)");
            fadeOut = Config.Bind("Audio", "FadeOutSeconds", 2f, "Fade out when Canyon Cookoff starts");
            fadeIn = Config.Bind("Audio", "FadeInSeconds", 4f, "Fade in after it ends");
            quietDelay = Config.Bind("Audio", "QuietDelaySeconds", 1.5f, "Silence required before fading in");
            keyword = Config.Bind("Detection", "ClipNameKeyword", "cook",
                "Part of the official song's clip name. See LogOutput.log if speakers are not found");
            overrideCook = Config.Bind("Audio", "OverrideCanyonCookoff", false,
                "Silence Canyon Cookoff and always play Windswept");
            clip = LoadEmbeddedWav("WindsweptLoop.wav");
        }

        void Update()
        {
            if (clip == null) return;

            speakers.RemoveAll(s => s.Original == null || s.Ours == null);

            scanTimer -= Time.unscaledDeltaTime;
            if (scanTimer <= 0f)
            {
                scanTimer = 3f;
                Scan();
            }

            bool officialPlaying = false;
            bool anyActive = false;
            foreach (var s in speakers)
            {
                if (!s.Original.isActiveAndEnabled) continue;
                anyActive = true;
                // timeSamples stays 0 while a scheduled song is still waiting to start
                if (s.Original.isPlaying && s.Original.timeSamples > 0) officialPlaying = true;
            }

            if (!anyActive)
            {
                gain = 0f;
                quietTime = 0f;
                StopAll();
                return;
            }

            quietTime = officialPlaying ? 0f : quietTime + Time.unscaledDeltaTime;
            bool wanted = overrideCook.Value || quietTime >= quietDelay.Value;
            float seconds = Mathf.Max(0.05f, wanted ? fadeIn.Value : fadeOut.Value);
            gain = Mathf.MoveTowards(gain, wanted ? 1f : 0f, Time.unscaledDeltaTime / seconds);

            if (gain <= 0f)
            {
                StopAll();
                return;
            }

            // Every speaker must share one playback position, or they echo each other
            int position = 0;
            foreach (var s in speakers)
            {
                if (s.Ours.isPlaying) { position = s.Ours.timeSamples; break; }
            }

            foreach (var s in speakers)
            {
                if (s.Original.volume > 0.01f) s.BaseVolume = s.Original.volume;
                s.Ours.volume = s.BaseVolume * Mathf.Clamp01(volume.Value) * gain;
                s.Ours.mute = s.Original.mute; // respects the in-game music mute

                if (s.Original.isActiveAndEnabled && !s.Ours.isPlaying)
                {
                    s.Ours.timeSamples = position;
                    s.Ours.Play();
                }
            }
        }

        // Runs after the game's own Update, so the game can't turn the volume back up this frame.
        // Volume is used rather than mute, which leaves the in-game mute button alone.
        void LateUpdate()
        {
            if (clip == null) return;

            foreach (var s in speakers)
            {
                if (s.Original == null) continue;

                if (overrideCook.Value)
                {
                    if (s.Original.volume > 0.01f) s.BaseVolume = s.Original.volume;
                    s.Original.volume = 0f;
                    s.Silenced = true;
                }
                else if (s.Silenced)
                {
                    s.Original.volume = s.BaseVolume;
                    s.Silenced = false;
                }
            }
        }

        // The menu is drawn on the desktop game window, not inside the headset
        void OnGUI()
        {
            var e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.F5)
            {
                showMenu = !showMenu;
                e.Use();
            }

            if (showMenu)
                menuRect = GUI.Window(73105, menuRect, DrawMenu, "Canyon Windswept (F5 to hide)");
        }

        void DrawMenu(int id)
        {
            GUILayout.Label("Windswept volume: " + Mathf.RoundToInt(volume.Value * 100f) + "%");
            float chosen = GUILayout.HorizontalSlider(volume.Value, 0f, 1f);
            if (!Mathf.Approximately(chosen, volume.Value)) volume.Value = chosen;

            GUILayout.Space(12f);
            string label = overrideCook.Value ? "Override Canyon Cookoff: ON" : "Override Canyon Cookoff: OFF";
            if (GUILayout.Button(label, GUILayout.Height(30f))) overrideCook.Value = !overrideCook.Value;

            GUI.DragWindow();
        }

        void StopAll()
        {
            foreach (var s in speakers)
                if (s.Ours.isPlaying) s.Ours.Stop();
        }

        void Scan()
        {
            var canyonSources = new List<AudioSource>();
            string key = keyword.Value.ToLowerInvariant();

            foreach (var source in Resources.FindObjectsOfTypeAll<AudioSource>())
            {
                if (source == null || !source.gameObject.scene.IsValid()) continue;
                if (source.gameObject.name == "WindsweptSpeaker") continue;
                if (!PathOf(source.transform).ToLowerInvariant().Contains("canyon")) continue;
                canyonSources.Add(source);

                string clipName = source.clip != null ? source.clip.name.ToLowerInvariant() : "";
                if (key.Length == 0 || !clipName.Contains(key)) continue;
                if (speakers.Exists(s => s.Original == source)) continue;

                speakers.Add(new Speaker
                {
                    Original = source,
                    Ours = CopySpeaker(source),
                    BaseVolume = source.volume > 0.01f ? source.volume : 1f
                });
                Logger.LogInfo("Added speaker: " + PathOf(source.transform) + " (" + clipName + ")");
            }

            if (speakers.Count == 0 && canyonSources.Count > 0 && !dumped)
            {
                dumped = true;
                Logger.LogWarning("No Canyon Cookoff speakers matched. Canyon audio sources:");
                foreach (var a in canyonSources)
                    Logger.LogWarning("  " + PathOf(a.transform) + " | clip=" + (a.clip ? a.clip.name : "none"));
            }
        }

        AudioSource CopySpeaker(AudioSource from)
        {
            var go = new GameObject("WindsweptSpeaker");
            go.transform.SetParent(from.transform, false);
            var to = go.AddComponent<AudioSource>();

            to.playOnAwake = false;
            to.loop = true;
            to.clip = clip;
            to.volume = 0f;
            to.outputAudioMixerGroup = from.outputAudioMixerGroup;
            to.priority = from.priority;
            to.panStereo = from.panStereo;
            to.spatialBlend = from.spatialBlend;
            to.spatialize = from.spatialize;
            to.reverbZoneMix = from.reverbZoneMix;
            to.dopplerLevel = from.dopplerLevel;
            to.spread = from.spread;
            to.minDistance = from.minDistance;
            to.maxDistance = from.maxDistance;
            to.rolloffMode = from.rolloffMode;

            foreach (AudioSourceCurveType type in Enum.GetValues(typeof(AudioSourceCurveType)))
            {
                if (type == AudioSourceCurveType.CustomRolloff && from.rolloffMode != AudioRolloffMode.Custom) continue;
                to.SetCustomCurve(type, from.GetCustomCurve(type));
            }
            return to;
        }

        static string PathOf(Transform t)
        {
            string path = t.gameObject.scene.name + ":" + t.name;
            for (var p = t.parent; p != null; p = p.parent) path = p.name + "/" + path;
            return path;
        }

        // Reads the 16-bit PCM WAV that is built into the DLL
        AudioClip LoadEmbeddedWav(string name)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (stream == null)
                {
                    Logger.LogError(name + " was not embedded in the DLL");
                    return null;
                }

                var r = new BinaryReader(stream);
                r.ReadBytes(12); // RIFF header
                int channels = 0, rate = 0;
                while (stream.Position < stream.Length)
                {
                    string id = new string(r.ReadChars(4));
                    int size = r.ReadInt32();
                    if (id == "fmt ")
                    {
                        r.ReadInt16();
                        channels = r.ReadInt16();
                        rate = r.ReadInt32();
                        r.ReadBytes(size - 8);
                    }
                    else if (id == "data")
                    {
                        byte[] bytes = r.ReadBytes(size);
                        var samples = new float[bytes.Length / 2];
                        for (int i = 0; i < samples.Length; i++)
                            samples[i] = BitConverter.ToInt16(bytes, i * 2) / 32768f;
                        var result = AudioClip.Create("WindsweptLoop", samples.Length / channels, channels, rate, false);
                        result.SetData(samples, 0);
                        return result;
                    }
                    else r.ReadBytes(size + (size & 1));
                }
            }
            Logger.LogError("No audio data in " + name);
            return null;
        }
    }
}
