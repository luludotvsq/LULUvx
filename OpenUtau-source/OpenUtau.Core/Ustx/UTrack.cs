using System;
using System.Collections.Generic;
using System.Linq;
using OpenUtau.Api;
using OpenUtau.Core.Render;
using OpenUtau.Classic;
using Serilog;
using YamlDotNet.Serialization;

namespace OpenUtau.Core.Ustx {
    public class URenderSettings {
        public string renderer;
        public string resampler;
        public string wavtool;
        public string rvcModel;

        [YamlIgnore] public IRenderer Renderer { get; set; }
        [YamlIgnore] public IResampler Resampler { get; set; }
        [YamlIgnore] public IWavtool Wavtool { get; set; }

        public void Validate(UTrack track) {
            // Live per-track RVC is deprecated; preserve load compatibility but clear stale settings.
            rvcModel = null;
            if (track.Singer == null || !track.Singer.Found) {
                renderer = null;
                Renderer = null;
                resampler = null;
                Resampler = null;
                wavtool = null;
                Wavtool = null;
                return;
            }
            if (string.IsNullOrEmpty(renderer)) {
                renderer = Renderers.GetDefaultRenderer(track.Singer.SingerType);
            }
            if (renderer != Renderer?.ToString()) {
                Renderer = Renderers.CreateRenderer(renderer);
            }
            if (renderer == Renderers.CLASSIC) {
                if (string.IsNullOrEmpty(resampler)) {
                    if (!Util.Preferences.Default.DefaultResamplers.TryGetValue(renderer, out resampler)) {
                        resampler = null;
                    }
                }
                if (string.IsNullOrEmpty(resampler) || resampler != Resampler?.ToString()) {
                    Resampler = ToolsManager.Inst.GetResampler(resampler);
                    resampler = Resampler.ToString();
                }
                if (string.IsNullOrEmpty(wavtool)) {
                    if (!Util.Preferences.Default.DefaultWavtools.TryGetValue(renderer, out wavtool)) {
                        wavtool = null;
                    }
                }
                if (string.IsNullOrEmpty(wavtool) || wavtool != Wavtool?.ToString()) {
                    Wavtool = ToolsManager.Inst.GetWavtool(wavtool);
                    wavtool = Wavtool.ToString();
                }
            } else {
                wavtool = null;
                Wavtool = null;
            }
        }

        public URenderSettings Clone() {
            return new URenderSettings {
                renderer = renderer,
                resampler = resampler,
                wavtool = wavtool,
            };
        }
    }

    public class UTrack {
        public string singer;
        public string phonemizer;
        public URenderSettings RendererSettings { get; set; } = new URenderSettings();

        private USinger singer_;

        [YamlIgnore]
        public USinger Singer {
            get => singer_;
            set {
                if (singer_ != value) {
                    singer_ = value;
                    VoiceColorExp = null;
                }
            }
        }
        [YamlIgnore] public Phonemizer Phonemizer { get; set; } = CreateFallbackPhonemizer();
        [YamlIgnore] public string PhonemizerTag => Phonemizer.Tag;
        [YamlIgnore] public int TrackNo { set; get; }
        public string TrackName { get; set; } = "New Track";
        public string TrackColor { get; set; } = "Purple";
        [YamlIgnore] public bool Muted { set; get; }
        public bool Mute { get; set; }
        public bool Solo { get; set; }
        public double Volume { set; get; }
        public double Pan { set; get; }

        public List<UExpressionDescriptor> TrackExpressions { get; set; } = new List<UExpressionDescriptor>();
        [YamlIgnore] public UExpressionDescriptor VoiceColorExp { set; get; }
        public string[] VoiceColorNames { get; set; } = new string[] { "" };

        public UTrack() {
        }
        public UTrack(UProject project) {
            int trackCount = 0;
            if (project.tracks != null && project.tracks.Count > 0) {
                trackCount = project.tracks.Max(t => int.TryParse(t.TrackName.Replace("Track", ""), out int result) ? result : 0);
                if (project.tracks.Count > trackCount) {
                    trackCount = project.tracks.Count;
                }
            }
            TrackName = "Track" + (trackCount + 1);
            Util.ProductDefaults.ApplyToTrack(this);
        }
        public UTrack(string trackName) {
            TrackName = trackName;
            Util.ProductDefaults.ApplyToTrack(this);
        }

        public bool TryGetExpDescriptor(UProject project, string abbr, out UExpressionDescriptor descriptor) {
            if (abbr == Format.Ustx.CLR && VoiceColorExp != null) {
                descriptor = VoiceColorExp;
                return true;
            }
            var trackExp = TrackExpressions.FirstOrDefault(e => e.abbr == abbr);
            if (trackExp != null) {
                descriptor = trackExp;
                return true;
            } else if (project.expressions.TryGetValue(abbr, out descriptor)) {
                return true;
            }
            return false;
        }

        public List<UExpressionDescriptor> GetSupportedExps(UProject project) {
            var list = new List<UExpressionDescriptor>();
            if (RendererSettings.Renderer == null) {
                return list;
            }
            var exps = project.expressions.Keys.ToList();
            exps.Union(TrackExpressions.Select(exp => exp.abbr));
            foreach (var abbr in exps) {
                if (TryGetExpDescriptor(project, abbr, out var descriptor) && RendererSettings.Renderer.SupportsExpression(descriptor)) {
                    list.Add(descriptor);
                }
            }
            return list;
        }

        public void OnSingerRefreshed() {
            if (Singer != null && Singer.Loaded && !SingerManager.Inst.Singers.ContainsKey(Singer.Id)) {
                Singer = USinger.CreateMissing(Singer.Name);
            }
            VoiceColorExp = null;
        }

        public void Validate(ValidateOptions options, UProject project) {
            if (Singer != null && Singer.Found) {
                Singer.EnsureLoaded();
            }
            if (RendererSettings == null) {
                RendererSettings = new URenderSettings();
            }
            RendererSettings.Validate(this);
            if (project.expressions.TryGetValue(Format.Ustx.CLR, out var descriptor)) {
                if (VoiceColorExp == null && Singer != null && Singer.Found && Singer.Loaded) {
                    VoiceColorExp = descriptor.Clone();
                    var colors = Singer.Subbanks.Select(subbank => subbank.Color).ToHashSet();
                    VoiceColorExp.options = colors.OrderBy(c => c).ToArray();
                    VoiceColorExp.max = VoiceColorExp.options.Length - 1;
                }
            }
        }

        public bool ValidateVoiceColor(out string[] oldColors, out string[] newColors) {
            bool discrepancy = false;
            oldColors = VoiceColorNames.ToArray();
            newColors = new string[0];

            if (Singer != null && Singer.Found && VoiceColorExp != null && VoiceColorExp.options.Length > 0) {
                newColors = VoiceColorExp.options.ToArray();

                if (VoiceColorNames.Length > 1) {
                    if (VoiceColorNames.Length != VoiceColorExp.options.Length) {
                        discrepancy = true;
                    } else {
                        for (int i = 0; i < VoiceColorNames.Length; i++) {
                            if (VoiceColorNames[i] != VoiceColorExp.options[i]) {
                                discrepancy = true;
                                break;
                            }
                        }
                    }
                }
                VoiceColorNames = VoiceColorExp.options.ToArray();
            }
            return discrepancy;
        }

        public void BeforeSave() {
            singer = Singer?.Id;
            phonemizer = Phonemizer.GetType().FullName;
            if (RendererSettings != null) {
                RendererSettings.rvcModel = null;
            }
            if (Singer != null && Singer.Found && VoiceColorExp != null && VoiceColorExp.options.Length > 0) {
                VoiceColorNames = VoiceColorExp.options.ToArray();
            } else {
                VoiceColorNames = new string[] { "" };
            }
        }

        public void AfterLoad(UProject project) {
            if (Phonemizer == null || !string.IsNullOrEmpty(phonemizer)) {
                try {
                    var factory = PhonemizerFactory.Get(phonemizer);
                    Phonemizer = factory?.Create();
                    phonemizer = null;
                } catch (Exception e) {
                    Log.Error(e, $"Failed to load phonemizer {phonemizer}");
                }
            }
            if (Phonemizer == null) {
                if (Singer != null &&
                    Singer.Found &&
                    !string.IsNullOrWhiteSpace(Singer.DefaultPhonemizer) &&
                    PhonemizerFactory.Get(Singer.DefaultPhonemizer) is { } singerDefaultFactory) {
                    Phonemizer = singerDefaultFactory.Create();
                } else if (string.Equals(singer, Util.ProductDefaults.DefaultSingerId, StringComparison.OrdinalIgnoreCase) &&
                    (PhonemizerFactory.Get(Util.ProductDefaults.DefaultPhonemizer) ??
                        PhonemizerFactory.Get(typeof(global::LULUvx.Core.DefaultPhonemizer))) is { } luluFactory) {
                    Phonemizer = luluFactory.Create();
                } else {
                    Phonemizer = CreateFallbackPhonemizer();
                }
            }
            if (Singer == null && !string.IsNullOrEmpty(singer)) {
                Singer = SingerManager.Inst.GetSinger(singer);
                if (Singer == null) {
                    Singer = USinger.CreateMissing(singer);
                }
            }
            if (RendererSettings == null) {
                RendererSettings = new URenderSettings();
            }
            RendererSettings.rvcModel = null;
            if (Singer != null && Singer.Found) {
                if (string.IsNullOrEmpty(RendererSettings.renderer)) {
                    RendererSettings.renderer = Renderers.GetDefaultRenderer(Singer.SingerType);
                }
            }
            TrackNo = project.tracks.IndexOf(this);
            if (!Solo && Mute) {
                Muted = true;
            }
        }

        static Phonemizer CreateFallbackPhonemizer() {
            return PhonemizerFactory.Get(typeof(global::OpenUtau.Core.DefaultPhonemizer))?.Create() ??
                new global::OpenUtau.Core.DefaultPhonemizer();
        }
    }
}
