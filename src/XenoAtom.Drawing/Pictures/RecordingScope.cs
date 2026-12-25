// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

namespace XenoAtom.Drawing;

/// <summary>The time in which a clip or a layer counts. Dispose it to end this: best with <c>using</c>.</summary>
/// <remarks>
/// The clips and the layers in it end too. To dispose it again does nothing, also when its recorder has already started another picture.
/// </remarks>
public readonly struct RecordingScope : IDisposable
{
    private readonly PictureRecorder? _recorder;
    private readonly long _recording;
    private readonly int _layer;
    private readonly int _clip;

    internal RecordingScope(PictureRecorder recorder, long recording, int layer, int clip)
    {
        _recorder = recorder;
        _recording = recording;
        _layer = layer;
        _clip = clip;
    }

    /// <summary>Ends the clip or the layer.</summary>
    public void Dispose() => _recorder?.End(_recording, _layer, _clip);
}
