namespace OpenUtau.Core.SingerSetup {
    public sealed class SingerSetupProgressInfo {
        public string StageKey { get; init; } = string.Empty;
        public string Message { get; init; } = string.Empty;
        public int? CompletedUnits { get; init; }
        public int? FailedUnits { get; init; }
        public int? TotalUnits { get; init; }
        public string CurrentItemLabel { get; init; } = string.Empty;
    }
}
