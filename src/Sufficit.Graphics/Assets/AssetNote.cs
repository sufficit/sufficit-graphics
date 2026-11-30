namespace Sufficit.Graphics.Assets;

/// <summary>
/// A fact a reader noticed while loading an asset (an ignored extension, derived tangents, KTX2 textures), kept in
/// <see cref="Scene.LoadNotes"/>. Renderers turn them into diagnostics; <c>sufficit-graphics inspect</c> prints them.
/// </summary>
/// <param name="Kind">What was noticed.</param>
/// <param name="Message">Readable text.</param>
/// <param name="Subject">The extension name, when there is one.</param>
/// <param name="Count">How many items it concerns (primitives, textures), at least 1.</param>
public sealed record AssetNote(AssetNoteKind Kind, string Message, string? Subject = null, int Count = 1)
{
    /// <inheritdoc />
    public override string ToString() => $"{Kind}: {Message}";
}
