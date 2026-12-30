# Guidelines

When you change a renderer, start with the smallest picture that would reveal a wrong result. Then draw it under conditions that can change how the renderer works.

## A draw must stand on its own

A path can look right on the first frame and leave a seam when you scroll. A reused tile may supply its coverage. A smaller area can put the same draw in another batch. Neither change should move an edge.

For the same inputs, a complete frame at full quality should give the same pixels on the same renderer and device. Inputs include the clip, the transform, the options, live images and any pixels the operation reads. They exclude the contents of a cache and the other shapes that happen to share a texture.

| Change one thing | Check |
| :--- | :--- |
| Draw a small area of the frame | Inside, compare with the whole frame. Outside, compare with the old pixels |
| Fill the caches, trim them, then draw again | Compare with a fresh renderer |
| Add a distant draw that needs another shader | Check the first draw down to the last stored bit |
| Move a bitmap to another place in a shared texture | Check the borders, the smaller levels and a crop beside a bright neighbor |
| Divide a CPU frame or change the thread count | Compare every byte |

See [AreaRenderingTests](../src/XenoAtom.Drawing.Vulkan.Tests/AreaRenderingTests.cs), [ReuseTests](../src/XenoAtom.Drawing.Vulkan.Tests/ReuseTests.cs) and [DividedFrameTests](../src/XenoAtom.Drawing.Tests/Rendering/DividedFrameTests.cs).

Compute positions from the pixel and the transform of the whole draw. An interpolation from the corners of a dirty rectangle changes when the rectangle changes. A filter may need source pixels outside it. Limit the final writes and work back to find the required reads.

## Keep the order where rounding matters

A change in the last bit of a number can move a pixel across a hard gradient stop. A red pixel can turn blue.

- In GLSL, mark the expression that makes the decision `precise`. A compiler can otherwise change the order or combine a product and a sum in one pipeline only.
- Use `MultiplyAdd` in [Rounding.glsl](../src/XenoAtom.Drawing.Vulkan/Shaders/Rounding.glsl) when a product and a sum belong together. A driver can still round once or twice. For a test of tangency that needs two rounded squares, keep the products separate.
- Keep a division where the quotient decides which side of an edge wins. Multiplying by a rounded reciprocal can split a single ray of a sweep gradient.
- Test the two endpoints of a mix and two equal colors. `MixColors` starts from the nearer endpoint to avoid losing it when the other color is much larger.

Keep the constraint local. The same calculation can run for every pixel of a window. [Measure](benchmarks.md) changes to a shared shader with the different paints and scenes that use it.

## Compare the two renderers

Write a slow reference for a geometric rule. Test random cases plus edge cases: boundary points, reversed contours, zero lengths and huge translations. Use doubles until the transform has brought the geometry into pixel space. Otherwise a small shape far from the origin can lose its width before it reaches the screen.

Share decisions such as the filter plan, sample positions and the [rounding of image coordinates](architecture.md#images). Keep the C# data layout in step with the shader. [ShaderStructureTests](../src/XenoAtom.Drawing.Vulkan.Tests/ShaderStructureTests.cs) reads the compiled shaders and checks field offsets and strides.

Across GPUs and between CPU and GPU, aim for equal pixels. Isolate each unavoidable difference. An 8-bit GPU target can round after every draw. At an exact half step a GPU can store either neighbor. Test for both at that boundary. Keep exact comparisons where the result is defined.

For a new discrepancy, separate the texture read, the shader and the final blend. The [sampler and blend studies](benchmarks.md#investigate-a-difference) help. In [SourceOver.glsl](../src/XenoAtom.Drawing.Vulkan/Shaders/SourceOver.glsl), for example, the shader decides how much background survives a nearly opaque source. This keeps hardware shortcuts from making a partial redraw differ from a full one.

## Values and loops

A point travels through many short methods. Taking its address can force the JIT to store it on the stack and reload it at each call. Check a caller that constructs, passes and uses the value. Look at its optimized code on Windows x64, Linux x64 and ARM64. The calling conventions differ. [MachineCodeTests](../src/XenoAtom.Drawing.Primitives.Tests/MachineCodeTests.cs) checks for calls, stack traffic and the number of instructions. [UsageCallers](../src/XenoAtom.Drawing.Primitives.MachineCode/UsageCallers.cs) has the code of a program: a hit test, a layout, a scroll. Add a case there when a short method gets long inside a real loop.

Points, sizes, rectangles and matrices are made of vectors. .NET passes them to a native function in vector registers, and a function in C that takes two `double` reads other registers. Nothing reports the wrong numbers. Pass the numbers one by one, or a pointer.

A zeroed options struct must behave like a newly constructed one. Arrays and omitted options can supply that value. Keep an unset bit or a nullable field for a nonzero default. Arithmetic on the stored value can change the last bit on the way back. Add new public structs to [PublicStructTests](../src/XenoAtom.Drawing.Vulkan.Tests/PublicStructTests.cs).

Use `Vector128` as the first SIMD implementation. It covers ARM64 and the usual x64 NativeAOT build. Compare wider and scalar loops with it. Include short inputs and lengths on either side of a vector boundary. Check the tail for writes beyond the span. Measure the effect on a real frame before keeping an extra implementation.

## Keep memory between frames

A short allocation in every draw can make a later frame pause for a collection. Warm up a representative sequence, repeat it and check `GC.GetAllocatedBytesForCurrentThread()` around the work. Count the work of helpers separately. The [test settings](../src/Directory.Build.props) keep pool threads alive and disable background collections so these events do not change the counter.

Give reusable lists to the object that needs them. A mutable collection copied by value can share an array while its counts diverge. Pass it by reference when a helper changes it. Return temporary buffers on every exit. Release references when clearing a list so an old frame cannot keep a large image alive.

A single large frame must not set the memory use forever. Test a large frame followed by many small ones. Also test a blinking caret between full frames. `FrameClock` and `ListUse` distinguish the two. A cache budget limits what stays between frames. Test with zero space and enough space, including after `Trim`.

A recorded command can run late, twice or never. Track its readers before you reuse GPU storage. Record two frames, change a writable image and submit the older frame last. It must still read its own copy. A `TextureImage` is deliberately live and reads the texture at execution.

## Bound the work

Check dimensions and products before allocating or indexing. Test empty, infinite and `NaN` coordinates before converting to integers. Bound subdivision, dash generation, nesting and visits to repeated pictures. A short sequence of pictures that each draw the previous one twice can cost more than a very long path.

If a feature adds work, account for it in `WorkLimiter` and the limits of both renderers. A work limit must make the same cut with a warm cache, a cold cache or a partial redraw. Report missing content in `OmittedBy` and lower quality in `ReducedBy`. Verify that a later ordinary draw still works.

Never wait for another thread with `Thread.Yield`, `Thread.Sleep(0)` or `SpinWait.SpinOnce` in a frame. On a busy computer they can give the processor away for a time slice, 10 ms on macOS, though the other thread is done after a microsecond. Spin with `Thread.SpinWait` for about as long as the work takes, then sleep until a signal, as [SharedWork](../src/XenoAtom.Drawing/Helpers/SharedWork.cs) does. Windows is an exception: there a wait can call other code of the program. The benchmark `pace` shows late frames.

Check cancellation inside long loops. Wait for every worker that can write to the target before returning. [FrameCancellationTests](../src/XenoAtom.Drawing.Tests/Rendering/FrameCancellationTests.cs) stops a frame at successive checks and uses the renderer again.

For a new recorded property, follow it through replay, comparison, work limits, both renderers and [the messages between processes](../src/XenoAtom.Drawing/Processes). Test a round trip with a value other than the default. A missing field can otherwise pass every test.
