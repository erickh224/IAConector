using System.ComponentModel;

namespace IAConector.Application.Exceptions {

    [Serializable]
    public class CustomFriendlyException : Exception {
        public EFriendlyExceptionType Type { get; private set; }

        public CustomFriendlyException(string valMessage) : base(valMessage) {

        }

        public CustomFriendlyException(string valMessage, EFriendlyExceptionType valType) : base($"{valMessage}") {
            Type = valType;

        }
    }

    public enum EFriendlyExceptionType {
        [Description("Success")]
        Success = 0,
        [Description("Error")]
        Error,
        [Description("Information")]
        Info,
        [Description("Warning")]
        Warning
    }
}