namespace IAConector.Desktop.Controls;

public enum StatusKind {
    Neutral,
    Ok,
    Warning,
    Error,
    Info,
    Busy
}

public enum MessageSeverity {
    Info,
    Success,
    Warning,
    Error
}

public enum StepState {
    Pending,
    Current,
    Done,
    Error
}

public enum ChecklistState {
    Pending,
    Active,
    Done,
    Optional,
    Warning,
    Error
}

public enum QrCardState {
    Loading,
    Active,
    Expired,
    Done
}

public enum FieldValidation {
    None,
    Valid,
    Invalid
}
