using System;
using System.Collections.Generic;
using System.IO;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using OpenUtau.Core.Format;

namespace OpenUtau.Core.SingerSetup {
    internal static class Stage1DemoAudioMixer {
        const float Epsilon = 1e-6f;
        const float MaxSampleMagnitude = 0.999f;
        const int Channels = 2;
        const int EnvelopeWindowFrames = 2048;
        const int EnvelopeHopFrames = 256;

        public static void CreateReferenceMatchedMix(
            string sourceAcapellaPath,
            string instrumentalPath,
            string convertedVocalPath,
            string outputPath) {
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);

            using var instrumentalInput = new OwnedAudioInput(instrumentalPath);
            var sampleRate = instrumentalInput.SampleProvider.WaveFormat.SampleRate;

            using var sourceAcapellaInput = new OwnedAudioInput(sourceAcapellaPath, sampleRate);
            using var convertedVocalInput = new OwnedAudioInput(convertedVocalPath, sampleRate);

            var instrumentalSamples = ReadAllSamples(EnsureStereo(instrumentalInput.SampleProvider, sampleRate));
            var sourceAcapellaSamples = ReadAllSamples(EnsureStereo(sourceAcapellaInput.SampleProvider, sampleRate));
            var convertedVocalSamples = ReadAllSamples(EnsureStereo(convertedVocalInput.SampleProvider, sampleRate));

            var matchedConvertedVocal = MatchEnvelope(sourceAcapellaSamples, convertedVocalSamples);
            var referenceMix = Mix(sourceAcapellaSamples, instrumentalSamples);
            var userMix = Mix(matchedConvertedVocal, instrumentalSamples);

            MatchFinalMixToReference(referenceMix, userMix);

            WaveFileWriter.CreateWaveFile16(
                outputPath,
                new ArraySampleProvider(
                    userMix,
                    WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, Channels)));
        }

        static float[] MatchEnvelope(float[] sourceAcapellaSamples, float[] convertedVocalSamples) {
            var targetFrameCount = convertedVocalSamples.Length / Channels;
            if (targetFrameCount == 0) {
                return Array.Empty<float>();
            }

            var anchors = BuildGainAnchors(sourceAcapellaSamples, convertedVocalSamples);
            if (anchors.Count == 0) {
                return ScaleCopy(
                    convertedVocalSamples,
                    ComputeGain(CalculateRms(sourceAcapellaSamples), CalculateRms(convertedVocalSamples)));
            }

            var matched = new float[convertedVocalSamples.Length];
            var anchorIndex = 0;
            for (var frame = 0; frame < targetFrameCount; frame++) {
                while (anchorIndex < anchors.Count - 2 && frame > anchors[anchorIndex + 1].FrameIndex) {
                    anchorIndex++;
                }

                var gain = InterpolateGain(anchors, anchorIndex, frame);
                var sampleIndex = frame * Channels;
                for (var channel = 0; channel < Channels; channel++) {
                    matched[sampleIndex + channel] = convertedVocalSamples[sampleIndex + channel] * gain;
                }
            }
            return matched;
        }

        static List<GainAnchor> BuildGainAnchors(float[] sourceAcapellaSamples, float[] convertedVocalSamples) {
            var sourceFrameCount = sourceAcapellaSamples.Length / Channels;
            var convertedFrameCount = convertedVocalSamples.Length / Channels;
            var frameCount = Math.Max(sourceFrameCount, convertedFrameCount);
            var anchors = new List<GainAnchor>();
            if (frameCount == 0) {
                return anchors;
            }

            for (var center = 0; center < frameCount; center += EnvelopeHopFrames) {
                anchors.Add(new GainAnchor {
                    FrameIndex = center,
                    Gain = CalculateWindowGain(sourceAcapellaSamples, convertedVocalSamples, center),
                });
            }
            if (anchors.Count == 0 || anchors[^1].FrameIndex != frameCount - 1) {
                anchors.Add(new GainAnchor {
                    FrameIndex = frameCount - 1,
                    Gain = CalculateWindowGain(sourceAcapellaSamples, convertedVocalSamples, frameCount - 1),
                });
            }
            return anchors;
        }

        static float CalculateWindowGain(float[] sourceAcapellaSamples, float[] convertedVocalSamples, int centerFrame) {
            var sourceLevel = CalculateWindowRms(sourceAcapellaSamples, centerFrame, EnvelopeWindowFrames);
            var convertedLevel = CalculateWindowRms(convertedVocalSamples, centerFrame, EnvelopeWindowFrames);
            return ClampGain(ComputeGain(sourceLevel, convertedLevel));
        }

        static float InterpolateGain(IReadOnlyList<GainAnchor> anchors, int anchorIndex, int frame) {
            var left = anchors[anchorIndex];
            var right = anchors[Math.Min(anchorIndex + 1, anchors.Count - 1)];
            if (left.FrameIndex == right.FrameIndex) {
                return left.Gain;
            }
            var amount = (frame - left.FrameIndex) / (float)(right.FrameIndex - left.FrameIndex);
            return left.Gain + (right.Gain - left.Gain) * amount;
        }

        static void MatchFinalMixToReference(float[] referenceMix, float[] userMix) {
            var targetRms = CalculateRms(referenceMix);
            var targetPeak = MathF.Min(CalculatePeak(referenceMix), MaxSampleMagnitude);
            ScaleInPlace(userMix, ComputeGain(targetRms, CalculateRms(userMix)));
            ApplySoftLimiter(userMix, targetPeak);

            var postLimitRms = CalculateRms(userMix);
            var postLimitPeak = CalculatePeak(userMix);
            if (postLimitRms <= Epsilon || postLimitPeak <= Epsilon) {
                return;
            }

            var makeUpGain = MathF.Min(
                ComputeGain(targetRms, postLimitRms),
                targetPeak / postLimitPeak);
            if (makeUpGain > 1.01f) {
                ScaleInPlace(userMix, makeUpGain);
                ApplySoftLimiter(userMix, targetPeak);
            }
        }

        static void ApplySoftLimiter(float[] samples, float peakLimit) {
            if (peakLimit <= Epsilon) {
                return;
            }
            var threshold = peakLimit * 0.82f;
            var headroom = Math.Max(peakLimit - threshold, Epsilon);
            for (var i = 0; i < samples.Length; i++) {
                var sample = samples[i];
                var magnitude = MathF.Abs(sample);
                if (magnitude <= threshold) {
                    continue;
                }

                var compressed = threshold + headroom * MathF.Tanh((magnitude - threshold) / headroom);
                samples[i] = MathF.Sign(sample) * MathF.Min(peakLimit, compressed);
            }
        }

        static float CalculateWindowRms(float[] samples, int centerFrame, int windowFrames) {
            if (samples.Length == 0) {
                return 0f;
            }

            var frameCount = samples.Length / Channels;
            var halfWindow = windowFrames / 2;
            var startFrame = Math.Max(0, centerFrame - halfWindow);
            var endFrame = Math.Min(frameCount, startFrame + windowFrames);
            if (endFrame <= startFrame) {
                return 0f;
            }

            double total = 0;
            var sampleCount = 0;
            for (var frame = startFrame; frame < endFrame; frame++) {
                var sampleIndex = frame * Channels;
                var monoSample = 0f;
                for (var channel = 0; channel < Channels; channel++) {
                    monoSample += samples[sampleIndex + channel];
                }
                monoSample /= Channels;
                total += monoSample * monoSample;
                sampleCount++;
            }

            return sampleCount == 0 ? 0f : (float)Math.Sqrt(total / sampleCount);
        }

        static float ComputeGain(float targetLevel, float currentLevel) {
            if (!float.IsFinite(targetLevel) || targetLevel <= Epsilon ||
                !float.IsFinite(currentLevel) || currentLevel <= Epsilon) {
                return 1f;
            }
            var gain = targetLevel / currentLevel;
            return float.IsFinite(gain) && gain > 0f ? gain : 1f;
        }

        static float ClampGain(float gain) {
            if (!float.IsFinite(gain) || gain <= 0f) {
                return 1f;
            }
            return Math.Clamp(gain, 0.35f, 12f);
        }

        static float[] ReadAllSamples(ISampleProvider provider) {
            var samples = new List<float>();
            var buffer = new float[4096];
            while (true) {
                var read = provider.Read(buffer, 0, buffer.Length);
                if (read == 0) {
                    break;
                }
                for (var i = 0; i < read; i++) {
                    samples.Add(buffer[i]);
                }
            }
            return samples.ToArray();
        }

        static float[] Mix(float[] left, float[] right) {
            var length = Math.Max(left.Length, right.Length);
            var mixed = new float[length];
            for (var i = 0; i < length; i++) {
                var leftSample = i < left.Length ? left[i] : 0f;
                var rightSample = i < right.Length ? right[i] : 0f;
                mixed[i] = leftSample + rightSample;
            }
            return mixed;
        }

        static float[] ScaleCopy(float[] samples, float gain) {
            var scaled = new float[samples.Length];
            for (var i = 0; i < samples.Length; i++) {
                scaled[i] = samples[i] * gain;
            }
            return scaled;
        }

        static void ScaleInPlace(float[] samples, float gain) {
            for (var i = 0; i < samples.Length; i++) {
                samples[i] *= gain;
            }
        }

        static float CalculateRms(float[] samples) {
            if (samples.Length == 0) {
                return 0f;
            }
            double total = 0;
            for (var i = 0; i < samples.Length; i++) {
                total += samples[i] * samples[i];
            }
            return (float)Math.Sqrt(total / samples.Length);
        }

        static float CalculatePeak(float[] samples) {
            var peak = 0f;
            for (var i = 0; i < samples.Length; i++) {
                peak = MathF.Max(peak, MathF.Abs(samples[i]));
            }
            return peak;
        }

        static ISampleProvider EnsureStereo(ISampleProvider provider, int sampleRate) {
            if (provider.WaveFormat.SampleRate != sampleRate) {
                provider = new WdlResamplingSampleProvider(provider, sampleRate);
            }
            return provider.WaveFormat.Channels switch {
                1 => provider.ToStereo(),
                2 => provider,
                _ => throw new InvalidOperationException("Stage 1 demo mixing only supports mono or stereo WAV inputs."),
            };
        }

        sealed class ArraySampleProvider : ISampleProvider {
            readonly float[] samples;
            int position;

            public ArraySampleProvider(float[] samples, WaveFormat waveFormat) {
                this.samples = samples;
                WaveFormat = waveFormat;
            }

            public WaveFormat WaveFormat { get; }

            public int Read(float[] buffer, int offset, int count) {
                var available = Math.Min(count, samples.Length - position);
                if (available <= 0) {
                    return 0;
                }
                Array.Copy(samples, position, buffer, offset, available);
                position += available;
                return available;
            }
        }

        sealed class OwnedAudioInput : IDisposable {
            readonly WaveStream stream;

            public OwnedAudioInput(string path, int? sampleRate = null) {
                stream = Wave.OpenFile(path);
                ISampleProvider provider = stream.ToSampleProvider();
                if (sampleRate.HasValue && provider.WaveFormat.SampleRate != sampleRate.Value) {
                    provider = new WdlResamplingSampleProvider(provider, sampleRate.Value);
                }
                SampleProvider = provider;
            }

            public ISampleProvider SampleProvider { get; }

            public void Dispose() {
                stream.Dispose();
            }
        }

        struct GainAnchor {
            public int FrameIndex { get; init; }
            public float Gain { get; init; }
        }
    }
}
