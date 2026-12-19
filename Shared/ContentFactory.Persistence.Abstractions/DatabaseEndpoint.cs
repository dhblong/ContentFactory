namespace ContentFactory.Persistence.Abstractions;

/// <summary>Provider-neutral connection details, as entered by the user.</summary>
public sealed record DatabaseEndpoint(string Server, int Port, string Database, string UserName, string Password);
