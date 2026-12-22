namespace MapleDock.App.Shared;

/// <summary>보여 줄 내용이 없을 때의 안내.</summary>
public sealed record Guide(string Title, string? Text = null);
