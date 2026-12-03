namespace Midss.Infrastructure.ModelRegistry;

/// <summary>Thrown when a registration that must create a new model finds one with the same task and version.</summary>
public sealed class DuplicateModelException : Exception
{
    public DuplicateModelException(string task, string version)
        : base($"Model with task '{task}' and version '{version}' already exists")
    {
    }
}
