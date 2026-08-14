namespace IAConector.Domain.Tools;
public static class LibToolString {

    public static string CleanIdentificationNumber(string idNumber) {
        return string.IsNullOrWhiteSpace(idNumber)
            ? string.Empty
            : new string(idNumber.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
    }
}