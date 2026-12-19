using System;

namespace BimContour.UI.State;

/// <summary>
///     Renderer-neutral state of a status banner: the message and the visual kind derived from the
///     error and busy flags. WPF, web and Avalonia renderers consume the same mapping.
/// </summary>
public sealed class StatusBannerState
{
    private StatusBannerState(StatusKind kind, string message)
    {
        Kind = kind;
        Message = message;
    }

    /// <summary>The presentation state.</summary>
    public StatusKind Kind { get; }

    /// <summary>The displayed message; empty when there is nothing to show.</summary>
    public string Message { get; }

    /// <summary>Whether the banner is shown.</summary>
    public bool IsVisible => Kind != StatusKind.Empty;

    /// <summary>Whether the error presentation is active.</summary>
    public bool IsError => Kind == StatusKind.Error;

    /// <summary>Whether the busy presentation is active.</summary>
    public bool IsBusy => Kind == StatusKind.Busy;

    /// <summary>
    ///     Derives the banner state. An error wins over a concurrent busy state, and an empty message
    ///     with no running operation hides the banner.
    /// </summary>
    /// <param name="message">The status message; null is treated as empty.</param>
    /// <param name="isError">Whether the message reports an error.</param>
    /// <param name="isBusy">Whether an operation is running.</param>
    /// <returns>The immutable presentation state.</returns>
    public static StatusBannerState From(string? message, bool isError, bool isBusy)
    {
        var normalizedMessage = message ?? string.Empty;
        var kind = isError
            ? StatusKind.Error
            : isBusy
                ? StatusKind.Busy
                : string.IsNullOrWhiteSpace(normalizedMessage)
                    ? StatusKind.Empty
                    : StatusKind.Normal;

        return new StatusBannerState(kind, normalizedMessage);
    }

    /// <summary>Creates a banner state with an explicit kind and message.</summary>
    /// <param name="kind">The desired presentation state.</param>
    /// <param name="message">The message text; null is treated as empty.</param>
    /// <returns>The immutable presentation state.</returns>
    public static StatusBannerState Create(StatusKind kind, string? message)
    {
        if (kind == StatusKind.Empty && !string.IsNullOrWhiteSpace(message))
        {
            throw new ArgumentException("An empty banner cannot carry a message.", nameof(message));
        }

        return new StatusBannerState(kind, message ?? string.Empty);
    }
}
