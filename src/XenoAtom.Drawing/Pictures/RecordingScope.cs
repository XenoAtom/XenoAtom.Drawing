// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>The time in which a clip counts. Dispose it to end the clip: best with <c>using</c>.</summary>
/// <remarks>
/// The clips in it end too. To dispose it again does nothing, also when its recorder has already started another picture.
/// </remarks>
public readonly struct RecordingScope : IDisposable
{
    private readonly PictureRecorder? _recorder;
    private readonly long _recording;
    private readonly int _clip;

    internal RecordingScope(PictureRecorder recorder, long recording, int clip)
    {
        _recorder = recorder;
        _recording = recording;
        _clip = clip;
    }

    /// <summary>Ends the clip.</summary>
    public void Dispose() => _recorder?.EndClip(_recording, _clip);
}
