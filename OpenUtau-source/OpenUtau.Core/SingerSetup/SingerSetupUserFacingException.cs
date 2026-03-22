using System;

namespace OpenUtau.Core.SingerSetup {
    public sealed class SingerSetupUserFacingException : Exception {
        public SingerSetupUserFacingException(
            string userTitle,
            string userBody,
            string technicalDetails,
            Exception? innerException = null) : base(userBody, innerException) {
            UserTitle = userTitle;
            UserBody = userBody;
            TechnicalDetails = technicalDetails;
        }

        public string UserTitle { get; }
        public string UserBody { get; }
        public string TechnicalDetails { get; }
    }
}
