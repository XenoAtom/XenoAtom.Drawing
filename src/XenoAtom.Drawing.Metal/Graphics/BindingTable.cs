// Copyright (c) Alexandre Mutel. All rights reserved.
// Licensed under the BSD-Clause 2 license.
// See license.txt file in the project root for full license information.

using System.Numerics;
using static Pomme.Metal;

namespace XenoAtom.Drawing.Metal.Graphics;

/// <summary>The resources that the shaders have, and which of them an encoder does not know yet.</summary>
/// <remarks>
/// The place of a resource follows from its set and its binding in the shaders, as eng/metal writes them: a resource of set 0 has the index of its binding, set 1 has the
/// sampler and the array of textures, and set 2 has one texture.
/// </remarks>
internal sealed unsafe class BindingTable
{
    /// <summary>The index of the constants, which are not in this table.</summary>
    public const int ConstantsIndex = 10;

    private const int TextureOfSet2 = 10;
    private const int FirstArrayTexture = 16;
    private const int MaxPlaces = 11;

    private readonly Place[] _buffers = new Place[MaxPlaces];
    private readonly Place[] _textures = new Place[MaxPlaces];
    private readonly nint[] _array = new nint[Gpu.CompiledShaders.ArrayTextures];
    private int _arrayCount;
    private nint _sampler;

    // A bit for each place
    private uint _newBuffers;
    private uint _newTextures;
    private bool _isArrayNew;
    private bool _isSamplerNew;

    public void Set(uint set, ResourceLayout layout, ReadOnlySpan<BindableResource> resources)
    {
        if (set == 1)
        {
            SetArray(resources);
            return;
        }
        var elements = layout.Elements;
        ArgumentOutOfRangeException.ThrowIfNotEqual(resources.Length, elements.Length);
        for (var i = 0; i < elements.Length; i++)
        {
            ref readonly var resource = ref resources[i];
            resource.ThrowIfDisposed();
            var isBuffer = elements[i].Kind == ResourceKind.StructuredBufferReadOnly;
            var index = set == 2 ? TextureOfSet2 : i;
            var place = new Place(resource.Handle, resource.Offset, elements[i].Stages);
            ref var last = ref (isBuffer ? _buffers : _textures)[index];
            if (last != place)
            {
                last = place;
                (isBuffer ? ref _newBuffers : ref _newTextures) |= 1u << index;
            }
        }
    }

    private void SetArray(ReadOnlySpan<BindableResource> resources)
    {
        foreach (ref readonly var resource in resources)
        {
            resource.ThrowIfDisposed();
        }
        if (resources[0].Handle != _sampler)
        {
            (_sampler, _isSamplerNew) = (resources[0].Handle, true);
        }
        var textures = resources[1..];
        for (var i = 0; i < textures.Length; i++)
        {
            if (_array[i] != textures[i].Handle)
            {
                (_array[i], _isArrayNew) = (textures[i].Handle, true);
            }
        }
        _isArrayNew |= textures.Length > _arrayCount;
        _arrayCount = textures.Length;
    }

    /// <summary>Says that the next encoder is a new one, which has nothing.</summary>
    public void Invalidate()
    {
        (_newBuffers, _newTextures) = (0, 0);
        for (var i = 0; i < MaxPlaces; i++)
        {
            _newBuffers |= _buffers[i].Handle != 0 ? 1u << i : 0;
            _newTextures |= _textures[i].Handle != 0 ? 1u << i : 0;
        }
        (_isArrayNew, _isSamplerNew) = (_arrayCount > 0, _sampler != 0);
    }

    /// <summary>Forgets all resources.</summary>
    public void Clear()
    {
        _buffers.AsSpan().Clear();
        _textures.AsSpan().Clear();
        _array.AsSpan().Clear();
        (_arrayCount, _sampler) = (0, 0);
        Invalidate();
    }

    /// <summary>Gives an encoder what it does not have yet.</summary>
    /// <param name="encoder">The encoder of a pass.</param>
    /// <param name="keeper">The recording, if it has to keep the resources itself.</param>
    public void Flush(MTLRenderCommandEncoderProtocol encoder, CommandRecording? keeper)
    {
        for (; _newBuffers != 0; _newBuffers &= _newBuffers - 1)
        {
            var i = BitOperations.TrailingZeroCount(_newBuffers);
            var place = _buffers[i];
            keeper?.Keep(place.Handle);
            if ((place.Stages & ShaderStages.Vertex) != 0)
            {
                encoder.SetVertexBufferOffsetAtIndex(new(place.Handle), place.Offset, (nuint)i);
            }
            if ((place.Stages & ShaderStages.Fragment) != 0)
            {
                encoder.SetFragmentBufferOffsetAtIndex(new(place.Handle), place.Offset, (nuint)i);
            }
        }
        for (; _newTextures != 0; _newTextures &= _newTextures - 1)
        {
            var i = BitOperations.TrailingZeroCount(_newTextures);
            var place = _textures[i];
            keeper?.Keep(place.Handle);
            if ((place.Stages & ShaderStages.Vertex) != 0)
            {
                encoder.SetVertexTextureAtIndex(new(place.Handle), (nuint)i);
            }
            if ((place.Stages & ShaderStages.Fragment) != 0)
            {
                encoder.SetFragmentTextureAtIndex(new(place.Handle), (nuint)i);
            }
        }
        if (_isSamplerNew)
        {
            keeper?.Keep(_sampler);
            encoder.SetFragmentSamplerStateAtIndex(new(_sampler), 0);
            _isSamplerNew = false;
        }
        if (_isArrayNew)
        {
            for (var i = 0; keeper is not null && i < _arrayCount; i++)
            {
                keeper.Keep(_array[i]);
            }
            fixed (nint* textures = _array)
            {
                encoder.SetFragmentTexturesWithRange((MTLTextureProtocol*)textures, new(FirstArrayTexture, (nuint)_arrayCount));
            }
            _isArrayNew = false;
        }
    }

    /// <inheritdoc cref="Flush(MTLRenderCommandEncoderProtocol, CommandRecording?)"/>
    public void Flush(MTLComputeCommandEncoderProtocol encoder, CommandRecording? keeper)
    {
        for (; _newBuffers != 0; _newBuffers &= _newBuffers - 1)
        {
            var i = BitOperations.TrailingZeroCount(_newBuffers);
            keeper?.Keep(_buffers[i].Handle);
            encoder.SetBufferOffsetAtIndex(new(_buffers[i].Handle), _buffers[i].Offset, (nuint)i);
        }
        for (; _newTextures != 0; _newTextures &= _newTextures - 1)
        {
            var i = BitOperations.TrailingZeroCount(_newTextures);
            keeper?.Keep(_textures[i].Handle);
            encoder.SetTextureAtIndex(new(_textures[i].Handle), (nuint)i);
        }
    }

    private readonly record struct Place(nint Handle, uint Offset, ShaderStages Stages);
}
