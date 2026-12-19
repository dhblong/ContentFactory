namespace ContentFactory.Settings.Application.Contracts;

public sealed record DatabaseSettingsDto(string Server, int Port, string Database, string UserName, string Password);
