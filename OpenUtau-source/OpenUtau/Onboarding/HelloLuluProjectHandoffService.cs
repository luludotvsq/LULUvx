using System;
using OpenUtau.App.ViewModels;
using OpenUtau.Core;
using OpenUtau.Core.SingerSetup;
using OpenUtau.Core.Ustx;
using OpenUtau.Core.Util;
using ReactiveUI;

namespace OpenUtau.App.Onboarding {
    public sealed class HelloLuluProjectHandoffService {
        readonly Action refreshSingers;
        readonly Func<string, USinger?> singerResolver;

        public HelloLuluProjectHandoffService(
            Action? refreshSingers = null,
            Func<string, USinger?>? singerResolver = null) {
            this.refreshSingers = refreshSingers ?? RefreshSingers;
            this.singerResolver = singerResolver ?? SingerManager.Inst.GetSinger;
        }

        public void ApplySuccessfulSingerSetupResult(SingerSetupSession session) {
            if (session == null) {
                throw new ArgumentNullException(nameof(session));
            }
            if (string.IsNullOrWhiteSpace(session.RegisteredSingerId)) {
                throw CreateMissingSingerException(
                    "The finished voicebank does not have a registered singer id yet.");
            }

            refreshSingers();

            var installedSinger = ResolveRequiredSinger(
                session.RegisteredSingerId,
                "I finished your voicebank, but I couldn't place it into the project yet.",
                $"The registered singer id '{session.RegisteredSingerId}' could not be resolved after refresh.");
            var luluSinger = ResolveRequiredSinger(
                ProductDefaults.DefaultSingerId,
                "I couldn't restore LULU to the project yet.",
                "The bundled LULU singer could not be resolved after refresh.");

            var project = DocManager.Inst.Project;
            DocManager.Inst.StartUndoGroup("command.track.singer");
            try {
                EnsureTrackCount(project, 2);
                EnsureTrackName(project, project.tracks[0], "Track1");
                EnsureTrackName(project, project.tracks[1], "Track2");
                TrackSingerAssignment.ApplyWithinActiveUndoGroup(project.tracks[1], luluSinger);
                TrackSingerAssignment.ApplyWithinActiveUndoGroup(project.tracks[0], installedSinger);
            } finally {
                if (DocManager.Inst.HasOpenUndoGroup) {
                    DocManager.Inst.EndUndoGroup();
                }
            }

            MessageBus.Current.SendMessage(new PianorollRefreshEvent("Part"));
        }

        static void EnsureTrackCount(UProject project, int requiredTrackCount) {
            while (project.tracks.Count < requiredTrackCount) {
                DocManager.Inst.ExecuteCmd(new AddTrackCommand(project, new UTrack(project) {
                    TrackNo = project.tracks.Count,
                }));
            }
        }

        static void EnsureTrackName(UProject project, UTrack track, string expectedName) {
            if (!string.Equals(track.TrackName, expectedName, StringComparison.Ordinal)) {
                DocManager.Inst.ExecuteCmd(new RenameTrackCommand(project, track, expectedName));
            }
        }

        USinger ResolveRequiredSinger(
            string singerId,
            string userBody,
            string technicalDetails) {
            var singer = singerResolver(singerId);
            if (singer != null && singer.Found) {
                return singer;
            }

            throw new SingerSetupUserFacingException(
                "I hit a snag in Stage 2",
                userBody,
                technicalDetails);
        }

        static SingerSetupUserFacingException CreateMissingSingerException(string technicalDetails) {
            return new SingerSetupUserFacingException(
                "I hit a snag in Stage 2",
                "I finished your voicebank, but I couldn't place it into the project yet. Your setup is still saved, so you can retry from here.",
                technicalDetails);
        }

        static void RefreshSingers() {
            SingerManager.Inst.SearchAllSingers();
            DocManager.Inst.ExecuteCmd(new SingersRefreshedNotification());
        }
    }
}
