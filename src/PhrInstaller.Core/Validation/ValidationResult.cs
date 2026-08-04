namespace PhrInstaller.Core.Validation;

public sealed record ValidationIssue(string Code, string Message, string? Location = null);

public sealed class ValidationResult
{
    private readonly List<ValidationIssue> _issues = [];

    public IReadOnlyList<ValidationIssue> Issues => _issues;
    public bool IsValid => _issues.Count == 0;

    public void Add(string code, string message, string? location = null) =>
        _issues.Add(new ValidationIssue(code, message, location));

    public void ThrowIfInvalid()
    {
        if (!IsValid)
        {
            throw new ManifestValidationException(_issues);
        }
    }
}

public sealed class ManifestValidationException(IReadOnlyList<ValidationIssue> issues)
    : Exception(string.Join(Environment.NewLine, issues.Select(issue => $"{issue.Code}: {issue.Message}")))
{
    public IReadOnlyList<ValidationIssue> Issues { get; } = issues;
}

