# Windows Release tests, 28 December 2026

All 29 Vulkan failures recurred when run individually on the original card.
Both cards failed the canvas gradient case with the pattern enabled and both GPU variants of `TinyAndHugeNumbers_KeepTheirMeaning`.
The other six projects had no failures. Five text tests were skipped.

The binaries came from `c1ede48323192b1fc64a2c4597346eb057267ef8`. Each command used `dotnet test -c Release --no-build` with detailed console logging.
The GPU selector was cleared before the non-Vulkan projects. GPU 1 was excluded.

| Test project or Vulkan device | Total | Passed | Failed | Skipped | Wall time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Vulkan · GPU 0 · NVIDIA GeForce RTX 4070 | 2,484 | 2,465 | 19 | 0 | 1,002.3 s |
| Vulkan · GPU 2 · AMD Radeon RX 7600 XT | 2,484 | 2,474 | 10 | 0 | 931.4 s |
| XenoAtom.Drawing.Docs.Tests | 118 | 118 | 0 | 0 | 7.1 s |
| XenoAtom.Drawing.Primitives.Tests | 604 | 604 | 0 | 0 | 27.3 s |
| XenoAtom.Drawing.Processes.Tests | 44 | 44 | 0 | 0 | 4.4 s |
| XenoAtom.Drawing.Tests | 1,763 | 1,763 | 0 | 0 | 104.5 s |
| XenoAtom.Drawing.Text.Tests | 830 | 825 | 0 | 5 | 19.9 s |
| XenoAtom.Drawing.Text.Words.Tests | 31 | 31 | 0 | 0 | 2.2 s |

## Skipped text tests

- `MarksInACircle_ComeToAnEnd`
- `FreeDesktopFiles_AreThoseOfAllFolders`
- `FreeDesktopFiles_FollowLinks`
- `FreeDesktopFiles_HaveFoldersWithoutVariables`
- `FreeDesktopFolders_HaveADefault_WhenAVariableHasNoAbsolutePath`

## Vulkan failures

Each case includes both complete failure messages, including any test output. Source paths are relative to the repository root. The isolated run used the exact test name, including the data row, with the same limits.

## GPU 0 · NVIDIA GeForce RTX 4070

### 0.1 `RandomImages_LookTheSame (Linear)`

#### Full suite

```text
  Failed RandomImages_LookTheSame (Linear) [655 ms]
  Error Message:
   Assertion failed. Expected value to be less than or equal to the upper bound.

upper bound: 20
actual:      216

Assert.IsLessThanOrEqualTo(20, largeCount)
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.BitmapRendererTests.RandomImages_LookTheSame(BlendSpace blendSpace) in src\XenoAtom.Drawing.Vulkan.Tests\BitmapRendererTests.cs:line 200
   at System.RuntimeMethodHandle.InvokeMethod(ObjectHandleOnStack target, Void** arguments, ObjectHandleOnStack sig, BOOL isConstructor, ObjectHandleOnStack result)
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:


 TestContext Messages:
 Image 1, Bitmap 108 × 50, Rgba8Srgb, Opaque, LinearMipmap, image: 3785 pixels differ by more than 1, 44 of them by more than 5, and 13 at most: pixel 301, 117 is #199196 instead of #0c9196
 Image 3, Bitmap 330 × 235, Rgba8Srgb, PremultipliedLinear, Linear, image: 1300 pixels differ by more than 1, 2 of them by more than 5, and 7 at most: pixel 252, 93 is #2ffbe9 instead of #28fce9
 Image 7, Bitmap 440 × 365, Rgba8Srgb, PremultipliedLinear, Cubic, image: 1 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 34, 60 is #8b0400 instead of #8b0600
 Image 9, Bitmap 1 × 101, Rgba8Srgb, Opaque, LinearMipmap, image: 1 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 59, 129 is #ec4943 instead of #ec4945
 Image 11, Bitmap 29 × 25, Rgba8Srgb, PremultipliedLinear, Linear, image: 1100 pixels differ by more than 1, 0 of them by more than 5, and 5 at most: pixel 191, 94 is #a349ce instead of #a344ce
 Image 15, Bitmap 120 × 85, Rgba8DisplayP3, Straight, Cubic, image: 1 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 253, 2 is #875e19 instead of #875e17
 Image 17, Bitmap 32 × 97, Rgba8Srgb, Opaque, LinearMipmap, image: 4994 pixels differ by more than 1, 65 of them by more than 5, and 15 at most: pixel 153, 150 is #1c7f8c instead of #0d7f8c
 Image 19, Bitmap 261 × 358, Rgb10Srgb, Opaque, Linear, image: 106 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 86, 22 is #800dbb instead of #8009bb
 Image 25, Bitmap 208 × 470, Rgba8Srgb, PremultipliedLinear, LinearMipmap, image: 3343 pixels differ by more than 1, 15 of them by more than 5, and 7 at most: pixel 182, 15 is #24b577 instead of #1db577
 Image 27, Bitmap 90 × 93, Rgba8DisplayP3, PremultipliedEncoded, Linear, image: 232 pixels differ by more than 1, 0 of them by more than 5, and 3 at most: pixel 156, 35 is #679837 instead of #669834
 Image 31, Bitmap 23 × 100, Rgba8Srgb, Opaque, Cubic, image: 6 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 40, 13 is #8cdd03 instead of #8cdd01
 Image 33, Bitmap 275 × 410, Rgba8DisplayP3, Straight, LinearMipmap, image: 621 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 150, 67 is #60b24f instead of #60b24b
 Image 35, Bitmap 355 × 492, Rgba8Srgb, Opaque, Linear, image: 4268 pixels differ by more than 1, 38 of them by more than 5, and 12 at most: pixel 53, 141 is #1d7e79 instead of #117e78
 Image 39, Bitmap 437 × 364, Bgra8Srgb, Straight, Cubic, image: 5 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 282, 44 is #90630a instead of #906308
 Image 40, Bitmap 3 × 3, Bgra8Srgb, PremultipliedEncoded, LinearMipmap, pattern Mirror Clamp: 3 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 79, 107 is #37d2bb instead of #35d2bb
 Image 41, Bitmap 415 × 459, Bgra8Srgb, PremultipliedEncoded, LinearMipmap, image: 1037 pixels differ by more than 1, 0 of them by more than 5, and 5 at most: pixel 38, 120 is #6c34a9 instead of #6c2fa8
 Image 43, Bitmap 380 × 474, Rgba8Srgb, PremultipliedLinear, Linear, image: 1868 pixels differ by more than 1, 2 of them by more than 5, and 6 at most: pixel 291, 31 is #8c3a87 instead of #8c3487
 Image 44, Bitmap 1 × 5, RgbaF16Linear, Straight, Nearest, pattern Clamp Mirror: 1 pixels differ by more than 1, 1 of them by more than 5, and 39 at most: pixel 233, 180 is #ccc540 instead of #a5bd4e
 Image 49, Bitmap 25 × 49, Rgba8Srgb, Opaque, LinearMipmap, image: 3341 pixels differ by more than 1, 36 of them by more than 5, and 9 at most: pixel 213, 113 is #ca3f22 instead of #ca3e19
 Image 50, Bitmap 284 × 290, RgbaF16Linear, Straight, Linear, pattern Clamp Clamp: 5 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 109, 3 is #9317a2 instead of #9319a2
 Image 57, Bitmap 46 × 107, RgbaF16Linear, PremultipliedEncoded, LinearMipmap, image: 1 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 262, 64 is #95ae2e instead of #95ad2c
 Image 58, Bitmap 4 × 4, Bgra8Srgb, PremultipliedEncoded, Linear, pattern Clamp Repeat: 1 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 253, 195 is #674ce2 instead of #664ae3
 Image 59, Bitmap 4 × 84, Rgba8Srgb, PremultipliedLinear, Linear, image: 2054 pixels differ by more than 1, 3 of them by more than 5, and 6 at most: pixel 98, 224 is #796f1f instead of #796f19
 Image 65, Bitmap 90 × 119, Bgra8Srgb, Straight, LinearMipmap, image: 75 pixels differ by more than 1, 0 of them by more than 5, and 3 at most: pixel 134, 110 is #1fe326 instead of #1ce425
 Image 67, Bitmap 90 × 70, Bgra8Srgb, PremultipliedEncoded, Linear, image: 142 pixels differ by more than 1, 0 of them by more than 5, and 3 at most: pixel 178, 77 is #3c9ed5 instead of #399ed5
 Image 73, Bitmap 33 × 12, Rgba8Srgb, PremultipliedLinear, LinearMipmap, image: 3051 pixels differ by more than 1, 8 of them by more than 5, and 8 at most: pixel 11, 236 is #fa6122 instead of #fa611a
 Image 74, Bitmap 333 × 297, Rgba8DisplayP3, Straight, Linear, pattern Clamp Mirror: 2 pixels differ by more than 1, 0 of them by more than 5, and 3 at most: pixel 291, 178 is #c41cad instead of #c419ad
 Image 83, Bitmap 107 × 86, Bgra8Srgb, PremultipliedEncoded, Linear, image: 354 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 195, 129 is #a522ac instead of #a51eac
 Image 87, Bitmap 79 × 24, Bgra8Srgb, Straight, Cubic, image: 43 pixels differ by more than 1, 0 of them by more than 5, and 3 at most: pixel 106, 133 is #307907 instead of #317904
 Image 89, Bitmap 480 × 401, Rgba8Srgb, PremultipliedLinear, LinearMipmap, image: 1330 pixels differ by more than 1, 2 of them by more than 5, and 6 at most: pixel 297, 105 is #25b2aa instead of #1fb2aa
 Image 91, Bitmap 32 × 106, Rgba8Srgb, PremultipliedLinear, Linear, image: 273 pixels differ by more than 1, 0 of them by more than 5, and 3 at most: pixel 283, 2 is #184fd6 instead of #154fd6
 33128 of 7372800 pixels differ by 2 to 5, and 216 by more
```

#### Isolated rerun

```text
  Failed RandomImages_LookTheSame (Linear) [2 s]
  Error Message:
   Assertion failed. Expected value to be less than or equal to the upper bound.

upper bound: 20
actual:      216

Assert.IsLessThanOrEqualTo(20, largeCount)
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.BitmapRendererTests.RandomImages_LookTheSame(BlendSpace blendSpace) in src\XenoAtom.Drawing.Vulkan.Tests\BitmapRendererTests.cs:line 200
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on NVIDIA GeForce RTX 4070, driver NVIDIA 610.88


 TestContext Messages:
 Image 1, Bitmap 108 × 50, Rgba8Srgb, Opaque, LinearMipmap, image: 3785 pixels differ by more than 1, 44 of them by more than 5, and 13 at most: pixel 301, 117 is #199196 instead of #0c9196
 Image 3, Bitmap 330 × 235, Rgba8Srgb, PremultipliedLinear, Linear, image: 1300 pixels differ by more than 1, 2 of them by more than 5, and 7 at most: pixel 252, 93 is #2ffbe9 instead of #28fce9
 Image 7, Bitmap 440 × 365, Rgba8Srgb, PremultipliedLinear, Cubic, image: 1 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 34, 60 is #8b0400 instead of #8b0600
 Image 9, Bitmap 1 × 101, Rgba8Srgb, Opaque, LinearMipmap, image: 1 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 59, 129 is #ec4943 instead of #ec4945
 Image 11, Bitmap 29 × 25, Rgba8Srgb, PremultipliedLinear, Linear, image: 1100 pixels differ by more than 1, 0 of them by more than 5, and 5 at most: pixel 191, 94 is #a349ce instead of #a344ce
 Image 15, Bitmap 120 × 85, Rgba8DisplayP3, Straight, Cubic, image: 1 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 253, 2 is #875e19 instead of #875e17
 Image 17, Bitmap 32 × 97, Rgba8Srgb, Opaque, LinearMipmap, image: 4994 pixels differ by more than 1, 65 of them by more than 5, and 15 at most: pixel 153, 150 is #1c7f8c instead of #0d7f8c
 Image 19, Bitmap 261 × 358, Rgb10Srgb, Opaque, Linear, image: 106 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 86, 22 is #800dbb instead of #8009bb
 Image 25, Bitmap 208 × 470, Rgba8Srgb, PremultipliedLinear, LinearMipmap, image: 3343 pixels differ by more than 1, 15 of them by more than 5, and 7 at most: pixel 182, 15 is #24b577 instead of #1db577
 Image 27, Bitmap 90 × 93, Rgba8DisplayP3, PremultipliedEncoded, Linear, image: 232 pixels differ by more than 1, 0 of them by more than 5, and 3 at most: pixel 156, 35 is #679837 instead of #669834
 Image 31, Bitmap 23 × 100, Rgba8Srgb, Opaque, Cubic, image: 6 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 40, 13 is #8cdd03 instead of #8cdd01
 Image 33, Bitmap 275 × 410, Rgba8DisplayP3, Straight, LinearMipmap, image: 621 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 150, 67 is #60b24f instead of #60b24b
 Image 35, Bitmap 355 × 492, Rgba8Srgb, Opaque, Linear, image: 4268 pixels differ by more than 1, 38 of them by more than 5, and 12 at most: pixel 53, 141 is #1d7e79 instead of #117e78
 Image 39, Bitmap 437 × 364, Bgra8Srgb, Straight, Cubic, image: 5 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 282, 44 is #90630a instead of #906308
 Image 40, Bitmap 3 × 3, Bgra8Srgb, PremultipliedEncoded, LinearMipmap, pattern Mirror Clamp: 3 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 79, 107 is #37d2bb instead of #35d2bb
 Image 41, Bitmap 415 × 459, Bgra8Srgb, PremultipliedEncoded, LinearMipmap, image: 1037 pixels differ by more than 1, 0 of them by more than 5, and 5 at most: pixel 38, 120 is #6c34a9 instead of #6c2fa8
 Image 43, Bitmap 380 × 474, Rgba8Srgb, PremultipliedLinear, Linear, image: 1868 pixels differ by more than 1, 2 of them by more than 5, and 6 at most: pixel 291, 31 is #8c3a87 instead of #8c3487
 Image 44, Bitmap 1 × 5, RgbaF16Linear, Straight, Nearest, pattern Clamp Mirror: 1 pixels differ by more than 1, 1 of them by more than 5, and 39 at most: pixel 233, 180 is #ccc540 instead of #a5bd4e
 Image 49, Bitmap 25 × 49, Rgba8Srgb, Opaque, LinearMipmap, image: 3341 pixels differ by more than 1, 36 of them by more than 5, and 9 at most: pixel 213, 113 is #ca3f22 instead of #ca3e19
 Image 50, Bitmap 284 × 290, RgbaF16Linear, Straight, Linear, pattern Clamp Clamp: 5 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 109, 3 is #9317a2 instead of #9319a2
 Image 57, Bitmap 46 × 107, RgbaF16Linear, PremultipliedEncoded, LinearMipmap, image: 1 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 262, 64 is #95ae2e instead of #95ad2c
 Image 58, Bitmap 4 × 4, Bgra8Srgb, PremultipliedEncoded, Linear, pattern Clamp Repeat: 1 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 253, 195 is #674ce2 instead of #664ae3
 Image 59, Bitmap 4 × 84, Rgba8Srgb, PremultipliedLinear, Linear, image: 2054 pixels differ by more than 1, 3 of them by more than 5, and 6 at most: pixel 98, 224 is #796f1f instead of #796f19
 Image 65, Bitmap 90 × 119, Bgra8Srgb, Straight, LinearMipmap, image: 75 pixels differ by more than 1, 0 of them by more than 5, and 3 at most: pixel 134, 110 is #1fe326 instead of #1ce425
 Image 67, Bitmap 90 × 70, Bgra8Srgb, PremultipliedEncoded, Linear, image: 142 pixels differ by more than 1, 0 of them by more than 5, and 3 at most: pixel 178, 77 is #3c9ed5 instead of #399ed5
 Image 73, Bitmap 33 × 12, Rgba8Srgb, PremultipliedLinear, LinearMipmap, image: 3051 pixels differ by more than 1, 8 of them by more than 5, and 8 at most: pixel 11, 236 is #fa6122 instead of #fa611a
 Image 74, Bitmap 333 × 297, Rgba8DisplayP3, Straight, Linear, pattern Clamp Mirror: 2 pixels differ by more than 1, 0 of them by more than 5, and 3 at most: pixel 291, 178 is #c41cad instead of #c419ad
 Image 83, Bitmap 107 × 86, Bgra8Srgb, PremultipliedEncoded, Linear, image: 354 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 195, 129 is #a522ac instead of #a51eac
 Image 87, Bitmap 79 × 24, Bgra8Srgb, Straight, Cubic, image: 43 pixels differ by more than 1, 0 of them by more than 5, and 3 at most: pixel 106, 133 is #307907 instead of #317904
 Image 89, Bitmap 480 × 401, Rgba8Srgb, PremultipliedLinear, LinearMipmap, image: 1330 pixels differ by more than 1, 2 of them by more than 5, and 6 at most: pixel 297, 105 is #25b2aa instead of #1fb2aa
 Image 91, Bitmap 32 × 106, Rgba8Srgb, PremultipliedLinear, Linear, image: 273 pixels differ by more than 1, 0 of them by more than 5, and 3 at most: pixel 283, 2 is #184fd6 instead of #154fd6
 33128 of 7372800 pixels differ by 2 to 5, and 216 by more
```

### 0.2 `RandomImages_LookTheSame (EncodedSrgb)`

#### Full suite

```text
  Failed RandomImages_LookTheSame (EncodedSrgb) [695 ms]
  Error Message:
   Assertion failed. Expected value to be less than or equal to the upper bound.

upper bound: 20
actual:      285

Assert.IsLessThanOrEqualTo(20, largeCount)
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.BitmapRendererTests.RandomImages_LookTheSame(BlendSpace blendSpace) in src\XenoAtom.Drawing.Vulkan.Tests\BitmapRendererTests.cs:line 200
   at InvokeStub_BitmapRendererTests.RandomImages_LookTheSame(Object, Span`1)
   at System.Reflection.MethodBaseInvoker.InvokeWithOneArg(Object obj, BindingFlags invokeAttr, Binder binder, Object[] parameters, CultureInfo culture)
  Standard Output Messages:


 TestContext Messages:
 Image 1, Bitmap 108 × 50, Rgba8Srgb, Opaque, LinearMipmap, image: 4032 pixels differ by more than 1, 44 of them by more than 5, and 13 at most: pixel 301, 117 is #199196 instead of #0c9196
 Image 3, Bitmap 330 × 235, Rgba8Srgb, PremultipliedLinear, Linear, image: 1525 pixels differ by more than 1, 7 of them by more than 5, and 13 at most: pixel 172, 16 is #533c2d instead of #533b20
 Image 7, Bitmap 440 × 365, Rgba8Srgb, PremultipliedLinear, Cubic, image: 3 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 34, 60 is #8b0400 instead of #8b0600
 Image 8, Bitmap 29 × 89, Rgba8DisplayP3, PremultipliedEncoded, LinearMipmap, pattern Repeat Mirror: 31 pixels differ by more than 1, 0 of them by more than 5, and 3 at most: pixel 208, 30 is #679cc0 instead of #649bc0
 Image 9, Bitmap 1 × 101, Rgba8Srgb, Opaque, LinearMipmap, image: 1 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 59, 129 is #ec4943 instead of #ec4945
 Image 11, Bitmap 29 × 25, Rgba8Srgb, PremultipliedLinear, Linear, image: 1686 pixels differ by more than 1, 2 of them by more than 5, and 6 at most: pixel 99, 49 is #733db8 instead of #7137b8
 Image 15, Bitmap 120 × 85, Rgba8DisplayP3, Straight, Cubic, image: 185 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 188, 137 is #a95b59 instead of #a95759
 Image 17, Bitmap 32 × 97, Rgba8Srgb, Opaque, LinearMipmap, image: 5325 pixels differ by more than 1, 65 of them by more than 5, and 15 at most: pixel 153, 150 is #1c7f8c instead of #0d7f8b
 Image 19, Bitmap 261 × 358, Rgb10Srgb, Opaque, Linear, image: 107 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 86, 22 is #800dbb instead of #8009bb
 Image 22, Bitmap 30 × 12, Bgra8Srgb, PremultipliedEncoded, Cubic, pattern Repeat Clamp: 21 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 123, 1 is #4321b3 instead of #4225b4
 Image 25, Bitmap 208 × 470, Rgba8Srgb, PremultipliedLinear, LinearMipmap, image: 1598 pixels differ by more than 1, 9 of them by more than 5, and 8 at most: pixel 41, 99 is #a7b123 instead of #a6b01b
 Image 27, Bitmap 90 × 93, Rgba8DisplayP3, PremultipliedEncoded, Linear, image: 1157 pixels differ by more than 1, 31 of them by more than 5, and 8 at most: pixel 13, 9 is #66acc7 instead of #5eabc7
 Image 31, Bitmap 23 × 100, Rgba8Srgb, Opaque, Cubic, image: 8 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 40, 13 is #8cdd03 instead of #8cdd01
 Image 33, Bitmap 275 × 410, Rgba8DisplayP3, Straight, LinearMipmap, image: 1015 pixels differ by more than 1, 8 of them by more than 5, and 9 at most: pixel 44, 74 is #75647d instead of #745b7c
 Image 35, Bitmap 355 × 492, Rgba8Srgb, Opaque, Linear, image: 4571 pixels differ by more than 1, 39 of them by more than 5, and 12 at most: pixel 53, 141 is #1d7e79 instead of #117e78
 Image 39, Bitmap 437 × 364, Bgra8Srgb, Straight, Cubic, image: 137 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 198, 150 is #804911 instead of #804a15
 Image 40, Bitmap 3 × 3, Bgra8Srgb, PremultipliedEncoded, LinearMipmap, pattern Mirror Clamp: 3 pixels differ by more than 1, 1 of them by more than 5, and 6 at most: pixel 79, 107 is #31ca94 instead of #2bca94
 Image 41, Bitmap 415 × 459, Bgra8Srgb, PremultipliedEncoded, LinearMipmap, image: 775 pixels differ by more than 1, 1 of them by more than 5, and 6 at most: pixel 99, 93 is #2795b0 instead of #2195b0
 Image 43, Bitmap 380 × 474, Rgba8Srgb, PremultipliedLinear, Linear, image: 1542 pixels differ by more than 1, 10 of them by more than 5, and 8 at most: pixel 234, 37 is #5c683f instead of #5c6837
 Image 44, Bitmap 1 × 5, RgbaF16Linear, Straight, Nearest, pattern Clamp Mirror: 1 pixels differ by more than 1, 1 of them by more than 5, and 41 at most: pixel 233, 180 is #ccc43f instead of #a3bd4d
 Image 47, Bitmap 4 × 3, Rgba8DisplayP3, PremultipliedEncoded, Cubic, image: 128 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 148, 134 is #b18040 instead of #b1803e
 Image 48, Bitmap 89 × 109, Rgba8DisplayP3, Straight, LinearMipmap, pattern Clamp Clamp: 37 pixels differ by more than 1, 0 of them by more than 5, and 5 at most: pixel 43, 92 is #84775d instead of #7f765c
 Image 49, Bitmap 25 × 49, Rgba8Srgb, Opaque, LinearMipmap, image: 3593 pixels differ by more than 1, 36 of them by more than 5, and 9 at most: pixel 213, 113 is #ca3f22 instead of #ca3e19
 Image 50, Bitmap 284 × 290, RgbaF16Linear, Straight, Linear, pattern Clamp Clamp: 15 pixels differ by more than 1, 0 of them by more than 5, and 3 at most: pixel 5, 15 is #408e81 instead of #3d8e81
 Image 55, Bitmap 2 × 3, Bgra8Srgb, Straight, Cubic, image: 524 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 85, 180 is #3bcf9b instead of #3dcf9b
 Image 57, Bitmap 46 × 107, RgbaF16Linear, PremultipliedEncoded, LinearMipmap, image: 8 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 262, 64 is #93a42d instead of #93a42b
 Image 58, Bitmap 4 × 4, Bgra8Srgb, PremultipliedEncoded, Linear, pattern Clamp Repeat: 5 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 164, 160 is #7268d6 instead of #736ad6
 Image 59, Bitmap 4 × 84, Rgba8Srgb, PremultipliedLinear, Linear, image: 1035 pixels differ by more than 1, 2 of them by more than 5, and 7 at most: pixel 98, 225 is #77691b instead of #776914
 Image 65, Bitmap 90 × 119, Bgra8Srgb, Straight, LinearMipmap, image: 1065 pixels differ by more than 1, 2 of them by more than 5, and 6 at most: pixel 240, 15 is #6e3cb7 instead of #6e36b7
 Image 67, Bitmap 90 × 70, Bgra8Srgb, PremultipliedEncoded, Linear, image: 895 pixels differ by more than 1, 2 of them by more than 5, and 6 at most: pixel 196, 67 is #aa4857 instead of #aa4257
 Image 73, Bitmap 33 × 12, Rgba8Srgb, PremultipliedLinear, LinearMipmap, image: 839 pixels differ by more than 1, 1 of them by more than 5, and 6 at most: pixel 222, 140 is #87cb29 instead of #87cb23
 Image 74, Bitmap 333 × 297, Rgba8DisplayP3, Straight, Linear, pattern Clamp Mirror: 9 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 217, 52 is #94754e instead of #947550
 Image 83, Bitmap 107 × 86, Bgra8Srgb, PremultipliedEncoded, Linear, image: 837 pixels differ by more than 1, 1 of them by more than 5, and 7 at most: pixel 19, 86 is #635430 instead of #625429
 Image 87, Bitmap 79 × 24, Bgra8Srgb, Straight, Cubic, image: 155 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 124, 192 is #813b54 instead of #813754
 Image 89, Bitmap 480 × 401, Rgba8Srgb, PremultipliedLinear, LinearMipmap, image: 1587 pixels differ by more than 1, 16 of them by more than 5, and 10 at most: pixel 143, 29 is #63399a instead of #622f9a
 Image 91, Bitmap 32 × 106, Rgba8Srgb, PremultipliedLinear, Linear, image: 1444 pixels differ by more than 1, 7 of them by more than 5, and 7 at most: pixel 262, 126 is #6eca8e instead of #67c98c
 35614 of 7372800 pixels differ by 2 to 5, and 285 by more
```

#### Isolated rerun

```text
  Failed RandomImages_LookTheSame (EncodedSrgb) [1 s]
  Error Message:
   Assertion failed. Expected value to be less than or equal to the upper bound.

upper bound: 20
actual:      285

Assert.IsLessThanOrEqualTo(20, largeCount)
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.BitmapRendererTests.RandomImages_LookTheSame(BlendSpace blendSpace) in src\XenoAtom.Drawing.Vulkan.Tests\BitmapRendererTests.cs:line 200
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on NVIDIA GeForce RTX 4070, driver NVIDIA 610.88


 TestContext Messages:
 Image 1, Bitmap 108 × 50, Rgba8Srgb, Opaque, LinearMipmap, image: 4032 pixels differ by more than 1, 44 of them by more than 5, and 13 at most: pixel 301, 117 is #199196 instead of #0c9196
 Image 3, Bitmap 330 × 235, Rgba8Srgb, PremultipliedLinear, Linear, image: 1525 pixels differ by more than 1, 7 of them by more than 5, and 13 at most: pixel 172, 16 is #533c2d instead of #533b20
 Image 7, Bitmap 440 × 365, Rgba8Srgb, PremultipliedLinear, Cubic, image: 3 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 34, 60 is #8b0400 instead of #8b0600
 Image 8, Bitmap 29 × 89, Rgba8DisplayP3, PremultipliedEncoded, LinearMipmap, pattern Repeat Mirror: 31 pixels differ by more than 1, 0 of them by more than 5, and 3 at most: pixel 208, 30 is #679cc0 instead of #649bc0
 Image 9, Bitmap 1 × 101, Rgba8Srgb, Opaque, LinearMipmap, image: 1 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 59, 129 is #ec4943 instead of #ec4945
 Image 11, Bitmap 29 × 25, Rgba8Srgb, PremultipliedLinear, Linear, image: 1686 pixels differ by more than 1, 2 of them by more than 5, and 6 at most: pixel 99, 49 is #733db8 instead of #7137b8
 Image 15, Bitmap 120 × 85, Rgba8DisplayP3, Straight, Cubic, image: 185 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 188, 137 is #a95b59 instead of #a95759
 Image 17, Bitmap 32 × 97, Rgba8Srgb, Opaque, LinearMipmap, image: 5325 pixels differ by more than 1, 65 of them by more than 5, and 15 at most: pixel 153, 150 is #1c7f8c instead of #0d7f8b
 Image 19, Bitmap 261 × 358, Rgb10Srgb, Opaque, Linear, image: 107 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 86, 22 is #800dbb instead of #8009bb
 Image 22, Bitmap 30 × 12, Bgra8Srgb, PremultipliedEncoded, Cubic, pattern Repeat Clamp: 21 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 123, 1 is #4321b3 instead of #4225b4
 Image 25, Bitmap 208 × 470, Rgba8Srgb, PremultipliedLinear, LinearMipmap, image: 1598 pixels differ by more than 1, 9 of them by more than 5, and 8 at most: pixel 41, 99 is #a7b123 instead of #a6b01b
 Image 27, Bitmap 90 × 93, Rgba8DisplayP3, PremultipliedEncoded, Linear, image: 1157 pixels differ by more than 1, 31 of them by more than 5, and 8 at most: pixel 13, 9 is #66acc7 instead of #5eabc7
 Image 31, Bitmap 23 × 100, Rgba8Srgb, Opaque, Cubic, image: 8 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 40, 13 is #8cdd03 instead of #8cdd01
 Image 33, Bitmap 275 × 410, Rgba8DisplayP3, Straight, LinearMipmap, image: 1015 pixels differ by more than 1, 8 of them by more than 5, and 9 at most: pixel 44, 74 is #75647d instead of #745b7c
 Image 35, Bitmap 355 × 492, Rgba8Srgb, Opaque, Linear, image: 4571 pixels differ by more than 1, 39 of them by more than 5, and 12 at most: pixel 53, 141 is #1d7e79 instead of #117e78
 Image 39, Bitmap 437 × 364, Bgra8Srgb, Straight, Cubic, image: 137 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 198, 150 is #804911 instead of #804a15
 Image 40, Bitmap 3 × 3, Bgra8Srgb, PremultipliedEncoded, LinearMipmap, pattern Mirror Clamp: 3 pixels differ by more than 1, 1 of them by more than 5, and 6 at most: pixel 79, 107 is #31ca94 instead of #2bca94
 Image 41, Bitmap 415 × 459, Bgra8Srgb, PremultipliedEncoded, LinearMipmap, image: 775 pixels differ by more than 1, 1 of them by more than 5, and 6 at most: pixel 99, 93 is #2795b0 instead of #2195b0
 Image 43, Bitmap 380 × 474, Rgba8Srgb, PremultipliedLinear, Linear, image: 1542 pixels differ by more than 1, 10 of them by more than 5, and 8 at most: pixel 234, 37 is #5c683f instead of #5c6837
 Image 44, Bitmap 1 × 5, RgbaF16Linear, Straight, Nearest, pattern Clamp Mirror: 1 pixels differ by more than 1, 1 of them by more than 5, and 41 at most: pixel 233, 180 is #ccc43f instead of #a3bd4d
 Image 47, Bitmap 4 × 3, Rgba8DisplayP3, PremultipliedEncoded, Cubic, image: 128 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 148, 134 is #b18040 instead of #b1803e
 Image 48, Bitmap 89 × 109, Rgba8DisplayP3, Straight, LinearMipmap, pattern Clamp Clamp: 37 pixels differ by more than 1, 0 of them by more than 5, and 5 at most: pixel 43, 92 is #84775d instead of #7f765c
 Image 49, Bitmap 25 × 49, Rgba8Srgb, Opaque, LinearMipmap, image: 3593 pixels differ by more than 1, 36 of them by more than 5, and 9 at most: pixel 213, 113 is #ca3f22 instead of #ca3e19
 Image 50, Bitmap 284 × 290, RgbaF16Linear, Straight, Linear, pattern Clamp Clamp: 15 pixels differ by more than 1, 0 of them by more than 5, and 3 at most: pixel 5, 15 is #408e81 instead of #3d8e81
 Image 55, Bitmap 2 × 3, Bgra8Srgb, Straight, Cubic, image: 524 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 85, 180 is #3bcf9b instead of #3dcf9b
 Image 57, Bitmap 46 × 107, RgbaF16Linear, PremultipliedEncoded, LinearMipmap, image: 8 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 262, 64 is #93a42d instead of #93a42b
 Image 58, Bitmap 4 × 4, Bgra8Srgb, PremultipliedEncoded, Linear, pattern Clamp Repeat: 5 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 164, 160 is #7268d6 instead of #736ad6
 Image 59, Bitmap 4 × 84, Rgba8Srgb, PremultipliedLinear, Linear, image: 1035 pixels differ by more than 1, 2 of them by more than 5, and 7 at most: pixel 98, 225 is #77691b instead of #776914
 Image 65, Bitmap 90 × 119, Bgra8Srgb, Straight, LinearMipmap, image: 1065 pixels differ by more than 1, 2 of them by more than 5, and 6 at most: pixel 240, 15 is #6e3cb7 instead of #6e36b7
 Image 67, Bitmap 90 × 70, Bgra8Srgb, PremultipliedEncoded, Linear, image: 895 pixels differ by more than 1, 2 of them by more than 5, and 6 at most: pixel 196, 67 is #aa4857 instead of #aa4257
 Image 73, Bitmap 33 × 12, Rgba8Srgb, PremultipliedLinear, LinearMipmap, image: 839 pixels differ by more than 1, 1 of them by more than 5, and 6 at most: pixel 222, 140 is #87cb29 instead of #87cb23
 Image 74, Bitmap 333 × 297, Rgba8DisplayP3, Straight, Linear, pattern Clamp Mirror: 9 pixels differ by more than 1, 0 of them by more than 5, and 2 at most: pixel 217, 52 is #94754e instead of #947550
 Image 83, Bitmap 107 × 86, Bgra8Srgb, PremultipliedEncoded, Linear, image: 837 pixels differ by more than 1, 1 of them by more than 5, and 7 at most: pixel 19, 86 is #635430 instead of #625429
 Image 87, Bitmap 79 × 24, Bgra8Srgb, Straight, Cubic, image: 155 pixels differ by more than 1, 0 of them by more than 5, and 4 at most: pixel 124, 192 is #813b54 instead of #813754
 Image 89, Bitmap 480 × 401, Rgba8Srgb, PremultipliedLinear, LinearMipmap, image: 1587 pixels differ by more than 1, 16 of them by more than 5, and 10 at most: pixel 143, 29 is #63399a instead of #622f9a
 Image 91, Bitmap 32 × 106, Rgba8Srgb, PremultipliedLinear, Linear, image: 1444 pixels differ by more than 1, 7 of them by more than 5, and 7 at most: pixel 262, 126 is #6eca8e instead of #67c98c
 35614 of 7372800 pixels differ by 2 to 5, and 285 by more
```

### 0.3 `AnHtmlCanvas_MixesTheNumbersOfSrgb (True)`

#### Full suite

```text
  Failed AnHtmlCanvas_MixesTheNumbersOfSrgb (True) [80 ms]
  Error Message:
   Assertion failed.
At (0, 0) expected #808080 and got #7f7f7f.
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.CanvasRenderingTests.Check(DrawingSurface canvas, Func`3 expected, Int32 tolerance) in src\XenoAtom.Drawing.Vulkan.Tests\CanvasRenderingTests.cs:line 311
   at XenoAtom.Drawing.Vulkan.Tests.CanvasRenderingTests.AnHtmlCanvas_MixesTheNumbersOfSrgb(Boolean gpu) in src\XenoAtom.Drawing.Vulkan.Tests\CanvasRenderingTests.cs:line 266
   at InvokeStub_CanvasRenderingTests.AnHtmlCanvas_MixesTheNumbersOfSrgb(Object, Span`1)
   at System.Reflection.MethodBaseInvoker.InvokeWithOneArg(Object obj, BindingFlags invokeAttr, Binder binder, Object[] parameters, CultureInfo culture)
```

#### Isolated rerun

```text
  Failed AnHtmlCanvas_MixesTheNumbersOfSrgb (True) [440 ms]
  Error Message:
   Assertion failed.
At (0, 0) expected #808080 and got #7f7f7f.
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.CanvasRenderingTests.Check(DrawingSurface canvas, Func`3 expected, Int32 tolerance) in src\XenoAtom.Drawing.Vulkan.Tests\CanvasRenderingTests.cs:line 311
   at XenoAtom.Drawing.Vulkan.Tests.CanvasRenderingTests.AnHtmlCanvas_MixesTheNumbersOfSrgb(Boolean gpu) in src\XenoAtom.Drawing.Vulkan.Tests\CanvasRenderingTests.cs:line 266
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on NVIDIA GeForce RTX 4070, driver NVIDIA 610.88
```

### 0.4 `OnlyTheCanvas_LeavesThePatternOutOfAnEncodedGradient (True)`

#### Full suite

```text
  Failed OnlyTheCanvas_LeavesThePatternOutOfAnEncodedGradient (True) [77 ms]
  Error Message:
   Assertion failed. Expected values to be equal.
At 1, 1 with pattern True

expected: #656565
actual:   #646464

Assert.AreEqual(new ColorRgba8(shade, shade, shade), pixels[i])
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.EncodedSurfaceTests.<OnlyTheCanvas_LeavesThePatternOutOfAnEncodedGradient>g__Check|2_0(ColorRgba8[] pixels, Boolean pattern) in src\XenoAtom.Drawing.Vulkan.Tests\EncodedSurfaceTests.cs:line 56
   at XenoAtom.Drawing.Vulkan.Tests.EncodedSurfaceTests.OnlyTheCanvas_LeavesThePatternOutOfAnEncodedGradient(Boolean gpu) in src\XenoAtom.Drawing.Vulkan.Tests\EncodedSurfaceTests.cs:line 40
   at InvokeStub_EncodedSurfaceTests.OnlyTheCanvas_LeavesThePatternOutOfAnEncodedGradient(Object, Span`1)
   at System.Reflection.MethodBaseInvoker.InvokeWithOneArg(Object obj, BindingFlags invokeAttr, Binder binder, Object[] parameters, CultureInfo culture)
```

#### Isolated rerun

```text
  Failed OnlyTheCanvas_LeavesThePatternOutOfAnEncodedGradient (True) [432 ms]
  Error Message:
   Assertion failed. Expected values to be equal.
At 1, 1 with pattern True

expected: #656565
actual:   #646464

Assert.AreEqual(new ColorRgba8(shade, shade, shade), pixels[i])
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.EncodedSurfaceTests.<OnlyTheCanvas_LeavesThePatternOutOfAnEncodedGradient>g__Check|2_0(ColorRgba8[] pixels, Boolean pattern) in src\XenoAtom.Drawing.Vulkan.Tests\EncodedSurfaceTests.cs:line 56
   at XenoAtom.Drawing.Vulkan.Tests.EncodedSurfaceTests.OnlyTheCanvas_LeavesThePatternOutOfAnEncodedGradient(Boolean gpu) in src\XenoAtom.Drawing.Vulkan.Tests\EncodedSurfaceTests.cs:line 40
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on NVIDIA GeForce RTX 4070, driver NVIDIA 610.88
```

### 0.5 `AGradientThatRoundsToNothing_LeavesNoColorForTheNextDraw (True)`

#### Full suite

```text
  Failed AGradientThatRoundsToNothing_LeavesNoColorForTheNextDraw (True) [81 ms]
  Error Message:
   Assertion failed. Expected values to be equal.

expected: 128
actual:   127

Assert.AreEqual((byte)128, bytes[i + 3])
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.EncodedSurfaceTests.AGradientThatRoundsToNothing_LeavesNoColorForTheNextDraw(Boolean gpu) in src\XenoAtom.Drawing.Vulkan.Tests\EncodedSurfaceTests.cs:line 140
   at InvokeStub_EncodedSurfaceTests.AGradientThatRoundsToNothing_LeavesNoColorForTheNextDraw(Object, Span`1)
   at System.Reflection.MethodBaseInvoker.InvokeWithOneArg(Object obj, BindingFlags invokeAttr, Binder binder, Object[] parameters, CultureInfo culture)
```

#### Isolated rerun

```text
  Failed AGradientThatRoundsToNothing_LeavesNoColorForTheNextDraw (True) [446 ms]
  Error Message:
   Assertion failed. Expected values to be equal.

expected: 128
actual:   127

Assert.AreEqual((byte)128, bytes[i + 3])
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.EncodedSurfaceTests.AGradientThatRoundsToNothing_LeavesNoColorForTheNextDraw(Boolean gpu) in src\XenoAtom.Drawing.Vulkan.Tests\EncodedSurfaceTests.cs:line 140
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on NVIDIA GeForce RTX 4070, driver NVIDIA 610.88
```

### 0.6 `WideRedAndPlus_KeepTheRedOfTheCanvas (True)`

#### Full suite

```text
  Failed WideRedAndPlus_KeepTheRedOfTheCanvas (True) [160 ms]
  Error Message:
   Assertion failed. Expected values to be equal.

expected: 128
actual:   127

Assert.AreEqual((byte)128, bytes[i + 3])
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.EncodedSurfaceTests.WideRedAndPlus_KeepTheRedOfTheCanvas(Boolean gpu) in src\XenoAtom.Drawing.Vulkan.Tests\EncodedSurfaceTests.cs:line 296
   at InvokeStub_EncodedSurfaceTests.WideRedAndPlus_KeepTheRedOfTheCanvas(Object, Span`1)
   at System.Reflection.MethodBaseInvoker.InvokeWithOneArg(Object obj, BindingFlags invokeAttr, Binder binder, Object[] parameters, CultureInfo culture)
```

#### Isolated rerun

```text
  Failed WideRedAndPlus_KeepTheRedOfTheCanvas (True) [555 ms]
  Error Message:
   Assertion failed. Expected values to be equal.

expected: 128
actual:   127

Assert.AreEqual((byte)128, bytes[i + 3])
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.EncodedSurfaceTests.WideRedAndPlus_KeepTheRedOfTheCanvas(Boolean gpu) in src\XenoAtom.Drawing.Vulkan.Tests\EncodedSurfaceTests.cs:line 296
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on NVIDIA GeForce RTX 4070, driver NVIDIA 610.88
```

### 0.7 `TinyAndHugeNumbers_KeepTheirMeaning (Gpu)`

#### Full suite

```text
  Failed TinyAndHugeNumbers_KeepTheirMeaning (Gpu) [6 ms]
  Error Message:
   Assertion failed. Expected value to be less than the upper bound.
Flood(#ffffff) > Curves(): <0, 0, 0, 1>

upper bound: 0.01
actual:      0.5

Assert.IsLessThan(0.01, Vector4D.GetError(new Vector4D(red, 0, 0, 1), pixels[30 * Width + 30]))
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.FilterGraphRenderingTests.<TinyAndHugeNumbers_KeepTheirMeaning>g__Check|23_0(Single red, LayerFilter filter, <>c__DisplayClass23_0&) in src\XenoAtom.Drawing.Vulkan.Tests\FilterGraphRenderingTests.cs:line 432
   at XenoAtom.Drawing.Vulkan.Tests.FilterGraphRenderingTests.TinyAndHugeNumbers_KeepTheirMeaning(PainterKind kind) in src\XenoAtom.Drawing.Vulkan.Tests\FilterGraphRenderingTests.cs:line 424
   at System.RuntimeMethodHandle.InvokeMethod(ObjectHandleOnStack target, Void** arguments, ObjectHandleOnStack sig, BOOL isConstructor, ObjectHandleOnStack result)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
```

#### Isolated rerun

```text
  Failed TinyAndHugeNumbers_KeepTheirMeaning (Gpu) [522 ms]
  Error Message:
   Assertion failed. Expected value to be less than the upper bound.
Flood(#ffffff) > Curves(): <0, 0, 0, 1>

upper bound: 0.01
actual:      0.5

Assert.IsLessThan(0.01, Vector4D.GetError(new Vector4D(red, 0, 0, 1), pixels[30 * Width + 30]))
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.FilterGraphRenderingTests.<TinyAndHugeNumbers_KeepTheirMeaning>g__Check|23_0(Single red, LayerFilter filter, <>c__DisplayClass23_0&) in src\XenoAtom.Drawing.Vulkan.Tests\FilterGraphRenderingTests.cs:line 432
   at XenoAtom.Drawing.Vulkan.Tests.FilterGraphRenderingTests.TinyAndHugeNumbers_KeepTheirMeaning(PainterKind kind) in src\XenoAtom.Drawing.Vulkan.Tests\FilterGraphRenderingTests.cs:line 424
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on NVIDIA GeForce RTX 4070, driver NVIDIA 610.88
```

### 0.8 `TinyAndHugeNumbers_KeepTheirMeaning (GpuWithDepth)`

#### Full suite

```text
  Failed TinyAndHugeNumbers_KeepTheirMeaning (GpuWithDepth) [3 ms]
  Error Message:
   Assertion failed. Expected value to be less than the upper bound.
Flood(#ffffff) > Curves(): <0, 0, 0, 1>

upper bound: 0.01
actual:      0.5

Assert.IsLessThan(0.01, Vector4D.GetError(new Vector4D(red, 0, 0, 1), pixels[30 * Width + 30]))
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.FilterGraphRenderingTests.<TinyAndHugeNumbers_KeepTheirMeaning>g__Check|23_0(Single red, LayerFilter filter, <>c__DisplayClass23_0&) in src\XenoAtom.Drawing.Vulkan.Tests\FilterGraphRenderingTests.cs:line 432
   at XenoAtom.Drawing.Vulkan.Tests.FilterGraphRenderingTests.TinyAndHugeNumbers_KeepTheirMeaning(PainterKind kind) in src\XenoAtom.Drawing.Vulkan.Tests\FilterGraphRenderingTests.cs:line 424
   at InvokeStub_FilterGraphRenderingTests.TinyAndHugeNumbers_KeepTheirMeaning(Object, Span`1)
   at System.Reflection.MethodBaseInvoker.InvokeWithOneArg(Object obj, BindingFlags invokeAttr, Binder binder, Object[] parameters, CultureInfo culture)
```

#### Isolated rerun

```text
  Failed TinyAndHugeNumbers_KeepTheirMeaning (GpuWithDepth) [563 ms]
  Error Message:
   Assertion failed. Expected value to be less than the upper bound.
Flood(#ffffff) > Curves(): <0, 0, 0, 1>

upper bound: 0.01
actual:      0.5

Assert.IsLessThan(0.01, Vector4D.GetError(new Vector4D(red, 0, 0, 1), pixels[30 * Width + 30]))
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.FilterGraphRenderingTests.<TinyAndHugeNumbers_KeepTheirMeaning>g__Check|23_0(Single red, LayerFilter filter, <>c__DisplayClass23_0&) in src\XenoAtom.Drawing.Vulkan.Tests\FilterGraphRenderingTests.cs:line 432
   at XenoAtom.Drawing.Vulkan.Tests.FilterGraphRenderingTests.TinyAndHugeNumbers_KeepTheirMeaning(PainterKind kind) in src\XenoAtom.Drawing.Vulkan.Tests\FilterGraphRenderingTests.cs:line 424
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on NVIDIA GeForce RTX 4070, driver NVIDIA 610.88
```

### 0.9 `Vulkan_ExtremeNegativeMinWithPositiveMax_MatchesCpuAndPreservesMaxGain (-1000000000)`

#### Full suite

```text
  Failed Vulkan_ExtremeNegativeMinWithPositiveMax_MatchesCpuAndPreservesMaxGain (-1000000000) [2 ms]
  Error Message:
   Assertion failed. Expected value to be less than or equal to the upper bound.
Extreme min (-1e9) with max 2 on Vulkan: actual=1 expected=4

upper bound: 0.024
actual:      3

Assert.IsLessThanOrEqualTo(tol, Math.Abs(expected - actual))
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.GainMapRenderingTests.AssertHalfClose(Double expected, Double actual, String message, Double extraTol) in src\XenoAtom.Drawing.Vulkan.Tests\GainMapRenderingTests.cs:line 2281
   at XenoAtom.Drawing.Vulkan.Tests.GainMapRenderingTests.Vulkan_ExtremeNegativeMinWithPositiveMax_MatchesCpuAndPreservesMaxGain(Double minGain) in src\XenoAtom.Drawing.Vulkan.Tests\GainMapRenderingTests.cs:line 1600
   at System.RuntimeMethodHandle.InvokeMethod(ObjectHandleOnStack target, Void** arguments, ObjectHandleOnStack sig, BOOL isConstructor, ObjectHandleOnStack result)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
```

#### Isolated rerun

```text
  Failed Vulkan_ExtremeNegativeMinWithPositiveMax_MatchesCpuAndPreservesMaxGain (-1000000000) [497 ms]
  Error Message:
   Assertion failed. Expected value to be less than or equal to the upper bound.
Extreme min (-1e9) with max 2 on Vulkan: actual=1 expected=4

upper bound: 0.024
actual:      3

Assert.IsLessThanOrEqualTo(tol, Math.Abs(expected - actual))
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.GainMapRenderingTests.AssertHalfClose(Double expected, Double actual, String message, Double extraTol) in src\XenoAtom.Drawing.Vulkan.Tests\GainMapRenderingTests.cs:line 2281
   at XenoAtom.Drawing.Vulkan.Tests.GainMapRenderingTests.Vulkan_ExtremeNegativeMinWithPositiveMax_MatchesCpuAndPreservesMaxGain(Double minGain) in src\XenoAtom.Drawing.Vulkan.Tests\GainMapRenderingTests.cs:line 1600
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on NVIDIA GeForce RTX 4070, driver NVIDIA 610.88
```

### 0.10 `Vulkan_ExtremeNegativeMinWithPositiveMax_MatchesCpuAndPreservesMaxGain (-1E+300)`

#### Full suite

```text
  Failed Vulkan_ExtremeNegativeMinWithPositiveMax_MatchesCpuAndPreservesMaxGain (-1E+300) [1 ms]
  Error Message:
   Assertion failed. Expected value to be less than or equal to the upper bound.
Extreme min (-1e9) with max 2 on Vulkan: actual=1 expected=4

upper bound: 0.024
actual:      3

Assert.IsLessThanOrEqualTo(tol, Math.Abs(expected - actual))
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.GainMapRenderingTests.AssertHalfClose(Double expected, Double actual, String message, Double extraTol) in src\XenoAtom.Drawing.Vulkan.Tests\GainMapRenderingTests.cs:line 2281
   at XenoAtom.Drawing.Vulkan.Tests.GainMapRenderingTests.Vulkan_ExtremeNegativeMinWithPositiveMax_MatchesCpuAndPreservesMaxGain(Double minGain) in src\XenoAtom.Drawing.Vulkan.Tests\GainMapRenderingTests.cs:line 1600
   at InvokeStub_GainMapRenderingTests.Vulkan_ExtremeNegativeMinWithPositiveMax_MatchesCpuAndPreservesMaxGain(Object, Span`1)
   at System.Reflection.MethodBaseInvoker.InvokeWithOneArg(Object obj, BindingFlags invokeAttr, Binder binder, Object[] parameters, CultureInfo culture)
```

#### Isolated rerun

```text
  Failed Vulkan_ExtremeNegativeMinWithPositiveMax_MatchesCpuAndPreservesMaxGain (-1E+300) [482 ms]
  Error Message:
   Assertion failed. Expected value to be less than or equal to the upper bound.
Extreme min (-1e9) with max 2 on Vulkan: actual=1 expected=4

upper bound: 0.024
actual:      3

Assert.IsLessThanOrEqualTo(tol, Math.Abs(expected - actual))
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.GainMapRenderingTests.AssertHalfClose(Double expected, Double actual, String message, Double extraTol) in src\XenoAtom.Drawing.Vulkan.Tests\GainMapRenderingTests.cs:line 2281
   at XenoAtom.Drawing.Vulkan.Tests.GainMapRenderingTests.Vulkan_ExtremeNegativeMinWithPositiveMax_MatchesCpuAndPreservesMaxGain(Double minGain) in src\XenoAtom.Drawing.Vulkan.Tests\GainMapRenderingTests.cs:line 1600
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on NVIDIA GeForce RTX 4070, driver NVIDIA 610.88
```

### 0.11 `Images_HaveTheirColors (Gpu)`

#### Full suite

```text
  Failed Images_HaveTheirColors (Gpu) [105 ms]
  Error Message:
   Assertion failed.
Image 18, Bitmap 300 × 268, Rgba8DisplayP3, PremultipliedEncoded, Nearest, 112, 47, 288, 136, beside it: False, , pixel 76, 51: <1.1738509, -0.025404008, 0.44547608, 0.96862745> and not Vector4D { X = 1.1831908347321645, Y = -0.025358016452093454, Z = 0.44482560517997594, W = 0.9686274509803922 }, coverage 1
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.ImageRenderingTests.Check(TestPainter painter, Action`1 draw, Action`1 drawWhite, Func`2 reference, Double opacity, ImageFilter filter, String message) in src\XenoAtom.Drawing.Vulkan.Tests\ImageRenderingTests.cs:line 1344
   at XenoAtom.Drawing.Vulkan.Tests.ImageRenderingTests.Images_HaveTheirColors(PainterKind kind) in src\XenoAtom.Drawing.Vulkan.Tests\ImageRenderingTests.cs:line 398
   at System.RuntimeMethodHandle.InvokeMethod(ObjectHandleOnStack target, Void** arguments, ObjectHandleOnStack sig, BOOL isConstructor, ObjectHandleOnStack result)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:
 The largest error of a share: 0.500 of 1/256
```

#### Isolated rerun

```text
  Failed Images_HaveTheirColors (Gpu) [681 ms]
  Error Message:
   Assertion failed.
Image 18, Bitmap 300 × 268, Rgba8DisplayP3, PremultipliedEncoded, Nearest, 112, 47, 288, 136, beside it: False, , pixel 76, 51: <1.1738509, -0.025404008, 0.44547608, 0.96862745> and not Vector4D { X = 1.1831908347321645, Y = -0.025358016452093454, Z = 0.44482560517997594, W = 0.9686274509803922 }, coverage 1
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.ImageRenderingTests.Check(TestPainter painter, Action`1 draw, Action`1 drawWhite, Func`2 reference, Double opacity, ImageFilter filter, String message) in src\XenoAtom.Drawing.Vulkan.Tests\ImageRenderingTests.cs:line 1344
   at XenoAtom.Drawing.Vulkan.Tests.ImageRenderingTests.Images_HaveTheirColors(PainterKind kind) in src\XenoAtom.Drawing.Vulkan.Tests\ImageRenderingTests.cs:line 398
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on NVIDIA GeForce RTX 4070, driver NVIDIA 610.88
 The largest error of a share: 0.500 of 1/256
```

### 0.12 `Images_HaveTheirColors (GpuWithDepth)`

#### Full suite

```text
  Failed Images_HaveTheirColors (GpuWithDepth) [87 ms]
  Error Message:
   Assertion failed.
Image 18, Bitmap 300 × 268, Rgba8DisplayP3, PremultipliedEncoded, Nearest, 112, 47, 288, 136, beside it: False, , pixel 76, 51: <1.1738509, -0.025404008, 0.44547608, 0.96862745> and not Vector4D { X = 1.1831908347321645, Y = -0.025358016452093454, Z = 0.44482560517997594, W = 0.9686274509803922 }, coverage 1
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.ImageRenderingTests.Check(TestPainter painter, Action`1 draw, Action`1 drawWhite, Func`2 reference, Double opacity, ImageFilter filter, String message) in src\XenoAtom.Drawing.Vulkan.Tests\ImageRenderingTests.cs:line 1344
   at XenoAtom.Drawing.Vulkan.Tests.ImageRenderingTests.Images_HaveTheirColors(PainterKind kind) in src\XenoAtom.Drawing.Vulkan.Tests\ImageRenderingTests.cs:line 398
   at InvokeStub_ImageRenderingTests.Images_HaveTheirColors(Object, Span`1)
   at System.Reflection.MethodBaseInvoker.InvokeWithOneArg(Object obj, BindingFlags invokeAttr, Binder binder, Object[] parameters, CultureInfo culture)
```

#### Isolated rerun

```text
  Failed Images_HaveTheirColors (GpuWithDepth) [1 s]
  Error Message:
   Assertion failed.
Image 18, Bitmap 300 × 268, Rgba8DisplayP3, PremultipliedEncoded, Nearest, 112, 47, 288, 136, beside it: False, , pixel 76, 51: <1.1738509, -0.025404008, 0.44547608, 0.96862745> and not Vector4D { X = 1.1831908347321645, Y = -0.025358016452093454, Z = 0.44482560517997594, W = 0.9686274509803922 }, coverage 1
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.ImageRenderingTests.Check(TestPainter painter, Action`1 draw, Action`1 drawWhite, Func`2 reference, Double opacity, ImageFilter filter, String message) in src\XenoAtom.Drawing.Vulkan.Tests\ImageRenderingTests.cs:line 1344
   at XenoAtom.Drawing.Vulkan.Tests.ImageRenderingTests.Images_HaveTheirColors(PainterKind kind) in src\XenoAtom.Drawing.Vulkan.Tests\ImageRenderingTests.cs:line 398
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on NVIDIA GeForce RTX 4070, driver NVIDIA 610.88
 The largest error of a share: 0.500 of 1/256
```

### 0.13 `NineParts_HaveTheirColors (Gpu)`

#### Full suite

```text
  Failed NineParts_HaveTheirColors (Gpu) [273 ms]
  Error Message:
   Assertion failed.
Image 110, Bitmap 27 × 9, Rgba8Srgb, Opaque, LinearMipmap, 0, 1.232250299878535, 25.933247759441496, 7.682475620408802 into 5, 13, 122.9344250252165, 80.30873412327317, beside it: True, , pixel 107, 14: <0.29223633, 0.62109375, 0.8125, 1> and not Vector4D { X = 0.3020043365352801, Y = 0.6179631677236674, Z = 0.8153300469915357, W = 1 }, coverage 1
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.ImageRenderingTests.Check(TestPainter painter, Action`1 draw, Action`1 drawWhite, Func`2 reference, Double opacity, ImageFilter filter, String message) in src\XenoAtom.Drawing.Vulkan.Tests\ImageRenderingTests.cs:line 1344
   at XenoAtom.Drawing.Vulkan.Tests.ImageRenderingTests.NineParts_HaveTheirColors(PainterKind kind) in src\XenoAtom.Drawing.Vulkan.Tests\ImageRenderingTests.cs:line 434
   at System.RuntimeMethodHandle.InvokeMethod(ObjectHandleOnStack target, Void** arguments, ObjectHandleOnStack sig, BOOL isConstructor, ObjectHandleOnStack result)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
```

#### Isolated rerun

```text
  Failed NineParts_HaveTheirColors (Gpu) [874 ms]
  Error Message:
   Assertion failed.
Image 110, Bitmap 27 × 9, Rgba8Srgb, Opaque, LinearMipmap, 0, 1.232250299878535, 25.933247759441496, 7.682475620408802 into 5, 13, 122.9344250252165, 80.30873412327317, beside it: True, , pixel 107, 14: <0.29223633, 0.62109375, 0.8125, 1> and not Vector4D { X = 0.3020043365352801, Y = 0.6179631677236674, Z = 0.8153300469915357, W = 1 }, coverage 1
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.ImageRenderingTests.Check(TestPainter painter, Action`1 draw, Action`1 drawWhite, Func`2 reference, Double opacity, ImageFilter filter, String message) in src\XenoAtom.Drawing.Vulkan.Tests\ImageRenderingTests.cs:line 1344
   at XenoAtom.Drawing.Vulkan.Tests.ImageRenderingTests.NineParts_HaveTheirColors(PainterKind kind) in src\XenoAtom.Drawing.Vulkan.Tests\ImageRenderingTests.cs:line 434
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on NVIDIA GeForce RTX 4070, driver NVIDIA 610.88
 The largest error of a share: 0.500 of 1/256
```

### 0.14 `NineParts_HaveTheirColors (GpuWithDepth)`

#### Full suite

```text
  Failed NineParts_HaveTheirColors (GpuWithDepth) [225 ms]
  Error Message:
   Assertion failed.
Image 110, Bitmap 27 × 9, Rgba8Srgb, Opaque, LinearMipmap, 0, 1.232250299878535, 25.933247759441496, 7.682475620408802 into 5, 13, 122.9344250252165, 80.30873412327317, beside it: True, , pixel 107, 14: <0.29223633, 0.62109375, 0.8125, 1> and not Vector4D { X = 0.3020043365352801, Y = 0.6179631677236674, Z = 0.8153300469915357, W = 1 }, coverage 1
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.ImageRenderingTests.Check(TestPainter painter, Action`1 draw, Action`1 drawWhite, Func`2 reference, Double opacity, ImageFilter filter, String message) in src\XenoAtom.Drawing.Vulkan.Tests\ImageRenderingTests.cs:line 1344
   at XenoAtom.Drawing.Vulkan.Tests.ImageRenderingTests.NineParts_HaveTheirColors(PainterKind kind) in src\XenoAtom.Drawing.Vulkan.Tests\ImageRenderingTests.cs:line 434
   at InvokeStub_ImageRenderingTests.NineParts_HaveTheirColors(Object, Span`1)
   at System.Reflection.MethodBaseInvoker.InvokeWithOneArg(Object obj, BindingFlags invokeAttr, Binder binder, Object[] parameters, CultureInfo culture)
```

#### Isolated rerun

```text
  Failed NineParts_HaveTheirColors (GpuWithDepth) [1 s]
  Error Message:
   Assertion failed.
Image 110, Bitmap 27 × 9, Rgba8Srgb, Opaque, LinearMipmap, 0, 1.232250299878535, 25.933247759441496, 7.682475620408802 into 5, 13, 122.9344250252165, 80.30873412327317, beside it: True, , pixel 107, 14: <0.29223633, 0.62109375, 0.8125, 1> and not Vector4D { X = 0.3020043365352801, Y = 0.6179631677236674, Z = 0.8153300469915357, W = 1 }, coverage 1
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.ImageRenderingTests.Check(TestPainter painter, Action`1 draw, Action`1 drawWhite, Func`2 reference, Double opacity, ImageFilter filter, String message) in src\XenoAtom.Drawing.Vulkan.Tests\ImageRenderingTests.cs:line 1344
   at XenoAtom.Drawing.Vulkan.Tests.ImageRenderingTests.NineParts_HaveTheirColors(PainterKind kind) in src\XenoAtom.Drawing.Vulkan.Tests\ImageRenderingTests.cs:line 434
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on NVIDIA GeForce RTX 4070, driver NVIDIA 610.88
 The largest error of a share: 0.500 of 1/256
```

### 0.15 `ManyPartsInOneFrame_KeepTheirOwnPixels`

#### Full suite

```text
  Failed ManyPartsInOneFrame_KeepTheirOwnPixels [132 ms]
  Error Message:
   Assertion failed. Expected values to be equal within tolerance.
Part 0 of 40

expected: 0.9734452903984125
actual:   0.9765625
delta:    0.002

Assert.AreEqual(expected, pixels[(int)((place.Top + y) * Width + place.Left + x)].X, <delta>)
  Stack Trace:
     at Microsoft.VisualStudio.TestTools.UnitTesting.Assert.AssertNonGenericAreEqualInterpolatedStringHandler.<>c__DisplayClass5_0.<.ctor>b__0(String userMessage, String expectedExpression, String actualExpression)
   at XenoAtom.Drawing.Vulkan.Tests.LargeImageRenderingTests.ManyPartsInOneFrame_KeepTheirOwnPixels() in src\XenoAtom.Drawing.Vulkan.Tests\LargeImageRenderingTests.cs:line 1046
   at System.RuntimeMethodHandle.InvokeMethod(ObjectHandleOnStack target, Void** arguments, ObjectHandleOnStack sig, BOOL isConstructor, ObjectHandleOnStack result)
   at System.Reflection.MethodBaseInvoker.InvokeWithNoArgs(Object obj, BindingFlags invokeAttr)
```

#### Isolated rerun

```text
  Failed ManyPartsInOneFrame_KeepTheirOwnPixels [515 ms]
  Error Message:
   Assertion failed. Expected values to be equal within tolerance.
Part 0 of 40

expected: 0.9734452903984125
actual:   0.9765625
delta:    0.002

Assert.AreEqual(expected, pixels[(int)((place.Top + y) * Width + place.Left + x)].X, <delta>)
  Stack Trace:
     at Microsoft.VisualStudio.TestTools.UnitTesting.Assert.AssertNonGenericAreEqualInterpolatedStringHandler.<>c__DisplayClass5_0.<.ctor>b__0(String userMessage, String expectedExpression, String actualExpression)
   at XenoAtom.Drawing.Vulkan.Tests.LargeImageRenderingTests.ManyPartsInOneFrame_KeepTheirOwnPixels() in src\XenoAtom.Drawing.Vulkan.Tests\LargeImageRenderingTests.cs:line 1046
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeWithNoArgs(Object obj, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on NVIDIA GeForce RTX 4070, driver NVIDIA 610.88
```

### 0.16 `OpenLayersInAnyClip_AreTheSameInEachRenderer (GpuWithDepth,EncodedSrgb,0)`

#### Full suite

```text
  Failed OpenLayersInAnyClip_AreTheSameInEachRenderer (GpuWithDepth,EncodedSrgb,0) [269 ms]
  Error Message:
   Assertion failed. Expected value to be less than the upper bound.
Picture 22, pixel 66, 110: <0.02439898, 0.12856369, 0.38947332, 1> instead of <0.024398804, 0.12670898, 0.4194336, 1>

upper bound: 0.012
actual:      0.029960274696350098

Assert.IsLessThan(0.012, worst.Error)
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.OpenLayerRenderingTests.OpenLayersInAnyClip_AreTheSameInEachRenderer(PainterKind kind, BlendSpace space, Int32 maxTextures) in src\XenoAtom.Drawing.Vulkan.Tests\OpenLayerRenderingTests.cs:line 57
   at InvokeStub_OpenLayerRenderingTests.OpenLayersInAnyClip_AreTheSameInEachRenderer(Object, Span`1)
   at System.Reflection.RuntimeMethodInfo.Invoke(Object obj, BindingFlags invokeAttr, Binder binder, Object[] parameters, CultureInfo culture)
  Standard Output Messages:


 TestContext Messages:
 Picture 22, pixel 66, 110: <0.02439898, 0.12856369, 0.38947332, 1> instead of <0.024398804, 0.12670898, 0.4194336, 1>
```

#### Isolated rerun

```text
  Failed OpenLayersInAnyClip_AreTheSameInEachRenderer (GpuWithDepth,EncodedSrgb,0) [2 s]
  Error Message:
   Assertion failed. Expected value to be less than the upper bound.
Picture 22, pixel 66, 110: <0.02439898, 0.12856369, 0.38947332, 1> instead of <0.024398804, 0.12670898, 0.4194336, 1>

upper bound: 0.012
actual:      0.029960274696350098

Assert.IsLessThan(0.012, worst.Error)
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.OpenLayerRenderingTests.OpenLayersInAnyClip_AreTheSameInEachRenderer(PainterKind kind, BlendSpace space, Int32 maxTextures) in src\XenoAtom.Drawing.Vulkan.Tests\OpenLayerRenderingTests.cs:line 57
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on NVIDIA GeForce RTX 4070, driver NVIDIA 610.88


 TestContext Messages:
 Picture 22, pixel 66, 110: <0.02439898, 0.12856369, 0.38947332, 1> instead of <0.024398804, 0.12670898, 0.4194336, 1>
```

### 0.17 `TransparentDisplayP3_ClipsAfterPremultiply_MatchesCpu`

#### Full suite

```text
  Failed TransparentDisplayP3_ClipsAfterPremultiply_MatchesCpu [3 ms]
  Error Message:
   Assertion failed. Expected values to be equal.

expected: 128
actual:   127

Assert.AreEqual(cpuRow[19], gpuPixels[4 * 8 + 4].A)
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.OutputColorRenderingTests.TransparentDisplayP3_ClipsAfterPremultiply_MatchesCpu() in src\XenoAtom.Drawing.Vulkan.Tests\OutputColorRenderingTests.cs:line 380
   at System.RuntimeMethodHandle.InvokeMethod(ObjectHandleOnStack target, Void** arguments, ObjectHandleOnStack sig, BOOL isConstructor, ObjectHandleOnStack result)
   at System.Reflection.MethodBaseInvoker.InvokeWithNoArgs(Object obj, BindingFlags invokeAttr)
```

#### Isolated rerun

```text
  Failed TransparentDisplayP3_ClipsAfterPremultiply_MatchesCpu [427 ms]
  Error Message:
   Assertion failed. Expected values to be equal.

expected: 128
actual:   127

Assert.AreEqual(cpuRow[19], gpuPixels[4 * 8 + 4].A)
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.OutputColorRenderingTests.TransparentDisplayP3_ClipsAfterPremultiply_MatchesCpu() in src\XenoAtom.Drawing.Vulkan.Tests\OutputColorRenderingTests.cs:line 380
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeWithNoArgs(Object obj, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on NVIDIA GeForce RTX 4070, driver NVIDIA 610.88
```

### 0.18 `Image_IsTheSameWithoutAGpu`

#### Full suite

```text
  Failed Image_IsTheSameWithoutAGpu [79 ms]
  Error Message:
   Assertion failed. Expected value to be less than or equal to the upper bound.
Scene 2: pixel 10, 38 is 25 instead of 28

upper bound: 2
actual:      3

Assert.IsLessThanOrEqualTo(2, Math.Abs(expected[i] - actual[i]))
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.PictureImageRenderingTests.Image_IsTheSameWithoutAGpu() in src\XenoAtom.Drawing.Vulkan.Tests\PictureImageRenderingTests.cs:line 89
   at System.RuntimeMethodHandle.InvokeMethod(ObjectHandleOnStack target, Void** arguments, ObjectHandleOnStack sig, BOOL isConstructor, ObjectHandleOnStack result)
   at System.Reflection.MethodBaseInvoker.InvokeWithNoArgs(Object obj, BindingFlags invokeAttr)
```

#### Isolated rerun

```text
  Failed Image_IsTheSameWithoutAGpu [1 s]
  Error Message:
   Assertion failed. Expected value to be less than or equal to the upper bound.
Scene 2: pixel 10, 38 is 25 instead of 28

upper bound: 2
actual:      3

Assert.IsLessThanOrEqualTo(2, Math.Abs(expected[i] - actual[i]))
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.PictureImageRenderingTests.Image_IsTheSameWithoutAGpu() in src\XenoAtom.Drawing.Vulkan.Tests\PictureImageRenderingTests.cs:line 89
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeWithNoArgs(Object obj, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on NVIDIA GeForce RTX 4070, driver NVIDIA 610.88
```

### 0.19 `AtExactHalves_OneLevelIsAsGoodAsTwo (Gpu)`

#### Full suite

```text
  Failed AtExactHalves_OneLevelIsAsGoodAsTwo (Gpu) [12 ms]
  Error Message:
   Assertion failed. Expected value to be less than the upper bound.
128, 96, Opaque, 1/2

upper bound: 0.75
actual:      0.8136419003975277

Assert.IsLessThan(0.75, largest)
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.ReducedImageTests.AtExactHalves_OneLevelIsAsGoodAsTwo(PainterKind kind) in src\XenoAtom.Drawing.Vulkan.Tests\ReducedImageTests.cs:line 114
   at System.RuntimeMethodHandle.InvokeMethod(ObjectHandleOnStack target, Void** arguments, ObjectHandleOnStack sig, BOOL isConstructor, ObjectHandleOnStack result)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
```

#### Isolated rerun

```text
  Failed AtExactHalves_OneLevelIsAsGoodAsTwo (Gpu) [433 ms]
  Error Message:
   Assertion failed. Expected value to be less than the upper bound.
128, 96, Opaque, 1/2

upper bound: 0.75
actual:      0.8136419003975277

Assert.IsLessThan(0.75, largest)
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.ReducedImageTests.AtExactHalves_OneLevelIsAsGoodAsTwo(PainterKind kind) in src\XenoAtom.Drawing.Vulkan.Tests\ReducedImageTests.cs:line 114
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on NVIDIA GeForce RTX 4070, driver NVIDIA 610.88
```

## GPU 2 · AMD Radeon RX 7600 XT

### 2.1 `LargeAreas_AreAsInACompleteFrame (Gradients, Images, Clips, Layers,16,False,R8_G8_B8_A8_UNorm)`

#### Full suite

```text
  Failed LargeAreas_AreAsInACompleteFrame (Gradients, Images, Clips, Layers,16,False,R8_G8_B8_A8_UNorm) [1 s]
  Error Message:
   Assertion failed.
Scene 3, frame 3, area 124, 13, 354, 224, pixel 134, 67, in the area: True: FFC23EF6 and not FFC23EF7. 1 pixels are wrong.
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.AreaRenderingTests.Check(UInt32[] expected, UInt32[] old, UInt32[] actual, PixelArea area, String message) in src\XenoAtom.Drawing.Vulkan.Tests\AreaRenderingTests.cs:line 753
   at XenoAtom.Drawing.Vulkan.Tests.AreaRenderingTests.CheckScenes(RandomSceneParts parts, Int32 count, Boolean hasDepth, PixelFormat format, Nullable`1 minAreaPixels, Nullable`1 minCommonPixels) in src\XenoAtom.Drawing.Vulkan.Tests\AreaRenderingTests.cs:line 142
   at XenoAtom.Drawing.Vulkan.Tests.AreaRenderingTests.LargeAreas_AreAsInACompleteFrame(RandomSceneParts parts, Int32 count, Boolean hasDepth, PixelFormat format) in src\XenoAtom.Drawing.Vulkan.Tests\AreaRenderingTests.cs:line 41
   at InvokeStub_AreaRenderingTests.LargeAreas_AreAsInACompleteFrame(Object, Span`1)
   at System.Reflection.MethodBaseInvoker.InvokeWithFewArgs(Object obj, BindingFlags invokeAttr, Binder binder, Object[] parameters, CultureInfo culture)
```

#### Isolated rerun

```text
  Failed LargeAreas_AreAsInACompleteFrame (Gradients, Images, Clips, Layers,16,False,R8_G8_B8_A8_UNorm) [2 s]
  Error Message:
   Assertion failed.
Scene 3, frame 3, area 124, 13, 354, 224, pixel 134, 67, in the area: True: FFC23EF6 and not FFC23EF7. 1 pixels are wrong.
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.AreaRenderingTests.Check(UInt32[] expected, UInt32[] old, UInt32[] actual, PixelArea area, String message) in src\XenoAtom.Drawing.Vulkan.Tests\AreaRenderingTests.cs:line 753
   at XenoAtom.Drawing.Vulkan.Tests.AreaRenderingTests.CheckScenes(RandomSceneParts parts, Int32 count, Boolean hasDepth, PixelFormat format, Nullable`1 minAreaPixels, Nullable`1 minCommonPixels) in src\XenoAtom.Drawing.Vulkan.Tests\AreaRenderingTests.cs:line 142
   at XenoAtom.Drawing.Vulkan.Tests.AreaRenderingTests.LargeAreas_AreAsInACompleteFrame(RandomSceneParts parts, Int32 count, Boolean hasDepth, PixelFormat format) in src\XenoAtom.Drawing.Vulkan.Tests\AreaRenderingTests.cs:line 41
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on AMD Radeon RX 7600 XT, driver AMD proprietary driver 2026.04.17 (LLPC)
```

### 2.2 `RareShapes_AreAsInACompleteFrame (Gradients, Images, Clips,16,False,R8_G8_B8_A8_UNorm,1000)`

#### Full suite

```text
  Failed RareShapes_AreAsInACompleteFrame (Gradients, Images, Clips,16,False,R8_G8_B8_A8_UNorm,1000) [274 ms]
  Error Message:
   Assertion failed.
Scene 3, frame 3, area 124, 13, 354, 224, pixel 134, 67, in the area: True: FFC23EF6 and not FFC23EF7. 1 pixels are wrong.
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.AreaRenderingTests.Check(UInt32[] expected, UInt32[] old, UInt32[] actual, PixelArea area, String message) in src\XenoAtom.Drawing.Vulkan.Tests\AreaRenderingTests.cs:line 753
   at XenoAtom.Drawing.Vulkan.Tests.AreaRenderingTests.CheckScenes(RandomSceneParts parts, Int32 count, Boolean hasDepth, PixelFormat format, Nullable`1 minAreaPixels, Nullable`1 minCommonPixels) in src\XenoAtom.Drawing.Vulkan.Tests\AreaRenderingTests.cs:line 142
   at XenoAtom.Drawing.Vulkan.Tests.AreaRenderingTests.RareShapes_AreAsInACompleteFrame(RandomSceneParts parts, Int32 count, Boolean hasDepth, PixelFormat format, Int64 minCommonPixels) in src\XenoAtom.Drawing.Vulkan.Tests\AreaRenderingTests.cs:line 49
   at InvokeStub_AreaRenderingTests.RareShapes_AreAsInACompleteFrame(Object, Span`1)
   at System.Reflection.MethodBaseInvoker.InvokeWithManyArgs(Object obj, BindingFlags invokeAttr, Binder binder, Object[] parameters, CultureInfo culture)
```

#### Isolated rerun

```text
  Failed RareShapes_AreAsInACompleteFrame (Gradients, Images, Clips,16,False,R8_G8_B8_A8_UNorm,1000) [1 s]
  Error Message:
   Assertion failed.
Scene 3, frame 3, area 124, 13, 354, 224, pixel 134, 67, in the area: True: FFC23EF6 and not FFC23EF7. 1 pixels are wrong.
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.AreaRenderingTests.Check(UInt32[] expected, UInt32[] old, UInt32[] actual, PixelArea area, String message) in src\XenoAtom.Drawing.Vulkan.Tests\AreaRenderingTests.cs:line 753
   at XenoAtom.Drawing.Vulkan.Tests.AreaRenderingTests.CheckScenes(RandomSceneParts parts, Int32 count, Boolean hasDepth, PixelFormat format, Nullable`1 minAreaPixels, Nullable`1 minCommonPixels) in src\XenoAtom.Drawing.Vulkan.Tests\AreaRenderingTests.cs:line 142
   at XenoAtom.Drawing.Vulkan.Tests.AreaRenderingTests.RareShapes_AreAsInACompleteFrame(RandomSceneParts parts, Int32 count, Boolean hasDepth, PixelFormat format, Int64 minCommonPixels) in src\XenoAtom.Drawing.Vulkan.Tests\AreaRenderingTests.cs:line 49
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeWithManyArgs(Object obj, BindingFlags invokeAttr, Binder binder, Object[] parameters, CultureInfo culture)
  Standard Output Messages:
 All tests run on AMD Radeon RX 7600 XT, driver AMD proprietary driver 2026.04.17 (LLPC)
```

### 2.3 `OnlyTheCanvas_LeavesThePatternOutOfAnEncodedGradient (True)`

#### Full suite

```text
  Failed OnlyTheCanvas_LeavesThePatternOutOfAnEncodedGradient (True) [90 ms]
  Error Message:
   Assertion failed. Expected values to be equal.
At 1, 1 with pattern True

expected: #656565
actual:   #646464

Assert.AreEqual(new ColorRgba8(shade, shade, shade), pixels[i])
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.EncodedSurfaceTests.<OnlyTheCanvas_LeavesThePatternOutOfAnEncodedGradient>g__Check|2_0(ColorRgba8[] pixels, Boolean pattern) in src\XenoAtom.Drawing.Vulkan.Tests\EncodedSurfaceTests.cs:line 56
   at XenoAtom.Drawing.Vulkan.Tests.EncodedSurfaceTests.OnlyTheCanvas_LeavesThePatternOutOfAnEncodedGradient(Boolean gpu) in src\XenoAtom.Drawing.Vulkan.Tests\EncodedSurfaceTests.cs:line 40
   at InvokeStub_EncodedSurfaceTests.OnlyTheCanvas_LeavesThePatternOutOfAnEncodedGradient(Object, Span`1)
   at System.Reflection.RuntimeMethodInfo.Invoke(Object obj, BindingFlags invokeAttr, Binder binder, Object[] parameters, CultureInfo culture)
```

#### Isolated rerun

```text
  Failed OnlyTheCanvas_LeavesThePatternOutOfAnEncodedGradient (True) [1 s]
  Error Message:
   Assertion failed. Expected values to be equal.
At 1, 1 with pattern True

expected: #656565
actual:   #646464

Assert.AreEqual(new ColorRgba8(shade, shade, shade), pixels[i])
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.EncodedSurfaceTests.<OnlyTheCanvas_LeavesThePatternOutOfAnEncodedGradient>g__Check|2_0(ColorRgba8[] pixels, Boolean pattern) in src\XenoAtom.Drawing.Vulkan.Tests\EncodedSurfaceTests.cs:line 56
   at XenoAtom.Drawing.Vulkan.Tests.EncodedSurfaceTests.OnlyTheCanvas_LeavesThePatternOutOfAnEncodedGradient(Boolean gpu) in src\XenoAtom.Drawing.Vulkan.Tests\EncodedSurfaceTests.cs:line 40
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on AMD Radeon RX 7600 XT, driver AMD proprietary driver 2026.04.17 (LLPC)
```

### 2.4 `Pairs1`

#### Full suite

```text
  Failed Pairs1 [997 ms]
  Error Message:
   Assertion failed. Expected values to be equal.
Gradients, seed 1, area 15, 5, 93, 85: 1 pixels of the image are not those of the frame from the atlas, by up to 1 steps: pixel 82, 84 is FF25D4A6 and not FF25D5A6

expected: 0
actual:   1

Assert.AreEqual(0, count)
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.RedrawRenderingTests.<CheckImage>g__Check|4_0(UInt32[] actual, String name, <>c__DisplayClass4_0&) in src\XenoAtom.Drawing.Vulkan.Tests\RedrawRenderingTests.cs:line 180
   at XenoAtom.Drawing.Vulkan.Tests.RedrawRenderingTests.CheckImage(UInt32[] fromEdges, UInt32[] fromAtlas, UInt32[] image, String message, Int32 width) in src\XenoAtom.Drawing.Vulkan.Tests\RedrawRenderingTests.cs:line 176
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.CheckParts(VulkanRenderer renderer, CacheBudgets& budgets, GpuTarget target, GpuTarget image, RandomScene scene, RenderOptions options, String message) in src\XenoAtom.Drawing.Vulkan.Tests\FeaturePairTests.cs:line 151
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.CheckPairs(Int32 test)
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.Pairs1() in src\XenoAtom.Drawing.Vulkan.Tests\FeaturePairTests.cs:line 37
   at System.RuntimeMethodHandle.InvokeMethod(ObjectHandleOnStack target, Void** arguments, ObjectHandleOnStack sig, BOOL isConstructor, ObjectHandleOnStack result)
   at System.Reflection.MethodBaseInvoker.InvokeWithNoArgs(Object obj, BindingFlags invokeAttr)
```

#### Isolated rerun

```text
  Failed Pairs1 [952 ms]
  Error Message:
   Assertion failed. Expected values to be equal.
Gradients, seed 1, area 15, 5, 93, 85: 1 pixels of the image are not those of the frame from the atlas, by up to 1 steps: pixel 82, 84 is FF25D4A6 and not FF25D5A6

expected: 0
actual:   1

Assert.AreEqual(0, count)
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.RedrawRenderingTests.<CheckImage>g__Check|4_0(UInt32[] actual, String name, <>c__DisplayClass4_0&) in src\XenoAtom.Drawing.Vulkan.Tests\RedrawRenderingTests.cs:line 180
   at XenoAtom.Drawing.Vulkan.Tests.RedrawRenderingTests.CheckImage(UInt32[] fromEdges, UInt32[] fromAtlas, UInt32[] image, String message, Int32 width) in src\XenoAtom.Drawing.Vulkan.Tests\RedrawRenderingTests.cs:line 176
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.CheckParts(VulkanRenderer renderer, CacheBudgets& budgets, GpuTarget target, GpuTarget image, RandomScene scene, RenderOptions options, String message) in src\XenoAtom.Drawing.Vulkan.Tests\FeaturePairTests.cs:line 151
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.CheckPairs(Int32 test)
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.Pairs1() in src\XenoAtom.Drawing.Vulkan.Tests\FeaturePairTests.cs:line 37
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeWithNoArgs(Object obj, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on AMD Radeon RX 7600 XT, driver AMD proprietary driver 2026.04.17 (LLPC)
```

### 2.5 `Pairs3`

#### Full suite

```text
  Failed Pairs3 [498 ms]
  Error Message:
   Assertion failed. Expected values to be equal.
Gradients, Text, seed 1, area 15, 5, 93, 85: 1 pixels of the image are not those of the frame from the atlas, by up to 1 steps: pixel 82, 84 is FF25D4A6 and not FF25D5A6

expected: 0
actual:   1

Assert.AreEqual(0, count)
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.RedrawRenderingTests.<CheckImage>g__Check|4_0(UInt32[] actual, String name, <>c__DisplayClass4_0&) in src\XenoAtom.Drawing.Vulkan.Tests\RedrawRenderingTests.cs:line 180
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.CheckParts(VulkanRenderer renderer, CacheBudgets& budgets, GpuTarget target, GpuTarget image, RandomScene scene, RenderOptions options, String message) in src\XenoAtom.Drawing.Vulkan.Tests\FeaturePairTests.cs:line 151
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.CheckPairs(Int32 test)
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.Pairs3() in src\XenoAtom.Drawing.Vulkan.Tests\FeaturePairTests.cs:line 43
   at System.RuntimeMethodHandle.InvokeMethod(ObjectHandleOnStack target, Void** arguments, ObjectHandleOnStack sig, BOOL isConstructor, ObjectHandleOnStack result)
   at System.Reflection.MethodBaseInvoker.InvokeWithNoArgs(Object obj, BindingFlags invokeAttr)
```

#### Isolated rerun

```text
  Failed Pairs3 [1 s]
  Error Message:
   Assertion failed. Expected values to be equal.
Gradients, Text, seed 1, area 15, 5, 93, 85: 1 pixels of the image are not those of the frame from the atlas, by up to 1 steps: pixel 82, 84 is FF25D4A6 and not FF25D5A6

expected: 0
actual:   1

Assert.AreEqual(0, count)
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.RedrawRenderingTests.<CheckImage>g__Check|4_0(UInt32[] actual, String name, <>c__DisplayClass4_0&) in src\XenoAtom.Drawing.Vulkan.Tests\RedrawRenderingTests.cs:line 180
   at XenoAtom.Drawing.Vulkan.Tests.RedrawRenderingTests.CheckImage(UInt32[] fromEdges, UInt32[] fromAtlas, UInt32[] image, String message, Int32 width) in src\XenoAtom.Drawing.Vulkan.Tests\RedrawRenderingTests.cs:line 176
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.CheckParts(VulkanRenderer renderer, CacheBudgets& budgets, GpuTarget target, GpuTarget image, RandomScene scene, RenderOptions options, String message) in src\XenoAtom.Drawing.Vulkan.Tests\FeaturePairTests.cs:line 151
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.CheckPairs(Int32 test)
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.Pairs3() in src\XenoAtom.Drawing.Vulkan.Tests\FeaturePairTests.cs:line 43
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeWithNoArgs(Object obj, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on AMD Radeon RX 7600 XT, driver AMD proprietary driver 2026.04.17 (LLPC)
```

### 2.6 `Pairs4`

#### Full suite

```text
  Failed Pairs4 [697 ms]
  Error Message:
   Assertion failed. Expected values to be equal.
Gradients, Shadows, seed 4, area 15, 5, 93, 85: 1 pixels of the image are not those of the frame from the atlas, by up to 1 steps: pixel 51, 14 is FF7DDBCD and not FF7DDACD

expected: 0
actual:   1

Assert.AreEqual(0, count)
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.RedrawRenderingTests.<CheckImage>g__Check|4_0(UInt32[] actual, String name, <>c__DisplayClass4_0&) in src\XenoAtom.Drawing.Vulkan.Tests\RedrawRenderingTests.cs:line 180
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.CheckParts(VulkanRenderer renderer, CacheBudgets& budgets, GpuTarget target, GpuTarget image, RandomScene scene, RenderOptions options, String message) in src\XenoAtom.Drawing.Vulkan.Tests\FeaturePairTests.cs:line 151
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.CheckPairs(Int32 test)
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.Pairs4() in src\XenoAtom.Drawing.Vulkan.Tests\FeaturePairTests.cs:line 46
   at System.RuntimeMethodHandle.InvokeMethod(ObjectHandleOnStack target, Void** arguments, ObjectHandleOnStack sig, BOOL isConstructor, ObjectHandleOnStack result)
   at System.Reflection.MethodBaseInvoker.InvokeWithNoArgs(Object obj, BindingFlags invokeAttr)
```

#### Isolated rerun

```text
  Failed Pairs4 [1 s]
  Error Message:
   Assertion failed. Expected values to be equal.
Gradients, Shadows, seed 4, area 15, 5, 93, 85: 1 pixels of the image are not those of the frame from the atlas, by up to 1 steps: pixel 51, 14 is FF7DDBCD and not FF7DDACD

expected: 0
actual:   1

Assert.AreEqual(0, count)
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.RedrawRenderingTests.<CheckImage>g__Check|4_0(UInt32[] actual, String name, <>c__DisplayClass4_0&) in src\XenoAtom.Drawing.Vulkan.Tests\RedrawRenderingTests.cs:line 180
   at XenoAtom.Drawing.Vulkan.Tests.RedrawRenderingTests.CheckImage(UInt32[] fromEdges, UInt32[] fromAtlas, UInt32[] image, String message, Int32 width) in src\XenoAtom.Drawing.Vulkan.Tests\RedrawRenderingTests.cs:line 176
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.CheckParts(VulkanRenderer renderer, CacheBudgets& budgets, GpuTarget target, GpuTarget image, RandomScene scene, RenderOptions options, String message) in src\XenoAtom.Drawing.Vulkan.Tests\FeaturePairTests.cs:line 151
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.CheckPairs(Int32 test)
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.Pairs4() in src\XenoAtom.Drawing.Vulkan.Tests\FeaturePairTests.cs:line 46
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeWithNoArgs(Object obj, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on AMD Radeon RX 7600 XT, driver AMD proprietary driver 2026.04.17 (LLPC)
```

### 2.7 `Pairs5`

#### Full suite

```text
  Failed Pairs5 [6 s]
  Error Message:
   Assertion failed. Expected values to be equal.
Pictures, Filters, seed 4, area 15, 5, 93, 85: 2 pixels of the image are not those of the frame from the atlas, by up to 1 steps: pixel 66, 5 is FFDFF600 and not FFE0F600

expected: 0
actual:   2

Assert.AreEqual(0, count)
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.RedrawRenderingTests.<CheckImage>g__Check|4_0(UInt32[] actual, String name, <>c__DisplayClass4_0&) in src\XenoAtom.Drawing.Vulkan.Tests\RedrawRenderingTests.cs:line 180
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.CheckParts(VulkanRenderer renderer, CacheBudgets& budgets, GpuTarget target, GpuTarget image, RandomScene scene, RenderOptions options, String message) in src\XenoAtom.Drawing.Vulkan.Tests\FeaturePairTests.cs:line 151
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.CheckPairs(Int32 test)
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.Pairs5() in src\XenoAtom.Drawing.Vulkan.Tests\FeaturePairTests.cs:line 49
   at System.RuntimeMethodHandle.InvokeMethod(ObjectHandleOnStack target, Void** arguments, ObjectHandleOnStack sig, BOOL isConstructor, ObjectHandleOnStack result)
   at System.Reflection.MethodBaseInvoker.InvokeWithNoArgs(Object obj, BindingFlags invokeAttr)
  Standard Output Messages:


 TestContext Messages:
 Text, Seamless, seed 4: 1 pixels differ by more than 1, 5 at most: pixel 108, 76 is #d1d1d7 instead of #d4d7dd
 Text, Seamless, seed 5: 3 pixels differ by more than 1, 2 at most: pixel 21, 28 is #98bbaa instead of #96baab
 Shadows, Filters, seed 5: 3 pixels differ by more than 1, 3 at most: pixel 49, 34 is #7fe37e instead of #80e182
 Clips, LayerBackdrops, seed 2: 1 pixels differ by more than 1, 2 at most: pixel 31, 48 is #7ca0a1 instead of #79a0a0
 Layers, LayerBackdrops, seed 2: 4 pixels differ by more than 1, 5 at most: pixel 33, 59 is #99a0b2 instead of #9fa0b5
 Modes, Filters, seed 6: 8 pixels differ by more than 1, 11 at most: pixel 102, 70 is #7394b2 instead of #708cbd
 Seamless, seed 1: 1 pixels differ by more than 1, 3 at most: pixel 93, 22 is #b2b983 instead of #b5b883
 Seamless, seed 4: 2 pixels differ by more than 1, 3 at most: pixel 85, 5 is #d1bcdd instead of #cebbda
 Seamless, seed 5: 1 pixels differ by more than 1, 2 at most: pixel 103, 72 is #718bd2 instead of #728dd0
 Seamless, Copies, seed 1: 1 pixels differ by more than 1, 3 at most: pixel 93, 22 is #b2b983 instead of #b5b883
 Seamless, Copies, seed 4: 2 pixels differ by more than 1, 3 at most: pixel 85, 5 is #d1bcdd instead of #cebbda
 Seamless, Copies, seed 5: 1 pixels differ by more than 1, 2 at most: pixel 103, 72 is #718bd2 instead of #728dd0
```

#### Isolated rerun

```text
  Failed Pairs5 [11 s]
  Error Message:
   Assertion failed. Expected values to be equal.
Pictures, Filters, seed 4, area 15, 5, 93, 85: 2 pixels of the image are not those of the frame from the atlas, by up to 1 steps: pixel 66, 5 is FFDFF600 and not FFE0F600

expected: 0
actual:   2

Assert.AreEqual(0, count)
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.RedrawRenderingTests.<CheckImage>g__Check|4_0(UInt32[] actual, String name, <>c__DisplayClass4_0&) in src\XenoAtom.Drawing.Vulkan.Tests\RedrawRenderingTests.cs:line 180
   at XenoAtom.Drawing.Vulkan.Tests.RedrawRenderingTests.CheckImage(UInt32[] fromEdges, UInt32[] fromAtlas, UInt32[] image, String message, Int32 width) in src\XenoAtom.Drawing.Vulkan.Tests\RedrawRenderingTests.cs:line 176
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.CheckParts(VulkanRenderer renderer, CacheBudgets& budgets, GpuTarget target, GpuTarget image, RandomScene scene, RenderOptions options, String message) in src\XenoAtom.Drawing.Vulkan.Tests\FeaturePairTests.cs:line 151
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.CheckPairs(Int32 test)
   at XenoAtom.Drawing.Vulkan.Tests.FeaturePairTests.Pairs5() in src\XenoAtom.Drawing.Vulkan.Tests\FeaturePairTests.cs:line 49
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeWithNoArgs(Object obj, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on AMD Radeon RX 7600 XT, driver AMD proprietary driver 2026.04.17 (LLPC)


 TestContext Messages:
 Text, Seamless, seed 4: 1 pixels differ by more than 1, 5 at most: pixel 108, 76 is #d1d1d7 instead of #d4d7dd
 Text, Seamless, seed 5: 3 pixels differ by more than 1, 2 at most: pixel 21, 28 is #98bbaa instead of #96baab
 Shadows, Filters, seed 5: 3 pixels differ by more than 1, 3 at most: pixel 49, 34 is #7fe37e instead of #80e182
 Clips, LayerBackdrops, seed 2: 1 pixels differ by more than 1, 2 at most: pixel 31, 48 is #7ca0a1 instead of #79a0a0
 Layers, LayerBackdrops, seed 2: 4 pixels differ by more than 1, 5 at most: pixel 33, 59 is #99a0b2 instead of #9fa0b5
 Modes, Filters, seed 6: 8 pixels differ by more than 1, 11 at most: pixel 102, 70 is #7394b2 instead of #708cbd
 Seamless, seed 1: 1 pixels differ by more than 1, 3 at most: pixel 93, 22 is #b2b983 instead of #b5b883
 Seamless, seed 4: 2 pixels differ by more than 1, 3 at most: pixel 85, 5 is #d1bcdd instead of #cebbda
 Seamless, seed 5: 1 pixels differ by more than 1, 2 at most: pixel 103, 72 is #718bd2 instead of #728dd0
 Seamless, Copies, seed 1: 1 pixels differ by more than 1, 3 at most: pixel 93, 22 is #b2b983 instead of #b5b883
 Seamless, Copies, seed 4: 2 pixels differ by more than 1, 3 at most: pixel 85, 5 is #d1bcdd instead of #cebbda
 Seamless, Copies, seed 5: 1 pixels differ by more than 1, 2 at most: pixel 103, 72 is #718bd2 instead of #728dd0
```

### 2.8 `TinyAndHugeNumbers_KeepTheirMeaning (Gpu)`

#### Full suite

```text
  Failed TinyAndHugeNumbers_KeepTheirMeaning (Gpu) [3 ms]
  Error Message:
   Assertion failed. Expected value to be less than the upper bound.
Flood(#ffffff) > Curves(): <0, 0, 0, 1>

upper bound: 0.01
actual:      0.5

Assert.IsLessThan(0.01, Vector4D.GetError(new Vector4D(red, 0, 0, 1), pixels[30 * Width + 30]))
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.FilterGraphRenderingTests.<TinyAndHugeNumbers_KeepTheirMeaning>g__Check|23_0(Single red, LayerFilter filter, <>c__DisplayClass23_0&) in src\XenoAtom.Drawing.Vulkan.Tests\FilterGraphRenderingTests.cs:line 432
   at XenoAtom.Drawing.Vulkan.Tests.FilterGraphRenderingTests.TinyAndHugeNumbers_KeepTheirMeaning(PainterKind kind) in src\XenoAtom.Drawing.Vulkan.Tests\FilterGraphRenderingTests.cs:line 424
   at System.RuntimeMethodHandle.InvokeMethod(ObjectHandleOnStack target, Void** arguments, ObjectHandleOnStack sig, BOOL isConstructor, ObjectHandleOnStack result)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
```

#### Isolated rerun

```text
  Failed TinyAndHugeNumbers_KeepTheirMeaning (Gpu) [1 s]
  Error Message:
   Assertion failed. Expected value to be less than the upper bound.
Flood(#ffffff) > Curves(): <0, 0, 0, 1>

upper bound: 0.01
actual:      0.5

Assert.IsLessThan(0.01, Vector4D.GetError(new Vector4D(red, 0, 0, 1), pixels[30 * Width + 30]))
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.FilterGraphRenderingTests.<TinyAndHugeNumbers_KeepTheirMeaning>g__Check|23_0(Single red, LayerFilter filter, <>c__DisplayClass23_0&) in src\XenoAtom.Drawing.Vulkan.Tests\FilterGraphRenderingTests.cs:line 432
   at XenoAtom.Drawing.Vulkan.Tests.FilterGraphRenderingTests.TinyAndHugeNumbers_KeepTheirMeaning(PainterKind kind) in src\XenoAtom.Drawing.Vulkan.Tests\FilterGraphRenderingTests.cs:line 424
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on AMD Radeon RX 7600 XT, driver AMD proprietary driver 2026.04.17 (LLPC)
```

### 2.9 `TinyAndHugeNumbers_KeepTheirMeaning (GpuWithDepth)`

#### Full suite

```text
  Failed TinyAndHugeNumbers_KeepTheirMeaning (GpuWithDepth) [2 ms]
  Error Message:
   Assertion failed. Expected value to be less than the upper bound.
Flood(#ffffff) > Curves(): <0, 0, 0, 1>

upper bound: 0.01
actual:      0.5

Assert.IsLessThan(0.01, Vector4D.GetError(new Vector4D(red, 0, 0, 1), pixels[30 * Width + 30]))
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.FilterGraphRenderingTests.<TinyAndHugeNumbers_KeepTheirMeaning>g__Check|23_0(Single red, LayerFilter filter, <>c__DisplayClass23_0&) in src\XenoAtom.Drawing.Vulkan.Tests\FilterGraphRenderingTests.cs:line 432
   at XenoAtom.Drawing.Vulkan.Tests.FilterGraphRenderingTests.TinyAndHugeNumbers_KeepTheirMeaning(PainterKind kind) in src\XenoAtom.Drawing.Vulkan.Tests\FilterGraphRenderingTests.cs:line 424
   at InvokeStub_FilterGraphRenderingTests.TinyAndHugeNumbers_KeepTheirMeaning(Object, Span`1)
   at System.Reflection.RuntimeMethodInfo.Invoke(Object obj, BindingFlags invokeAttr, Binder binder, Object[] parameters, CultureInfo culture)
```

#### Isolated rerun

```text
  Failed TinyAndHugeNumbers_KeepTheirMeaning (GpuWithDepth) [520 ms]
  Error Message:
   Assertion failed. Expected value to be less than the upper bound.
Flood(#ffffff) > Curves(): <0, 0, 0, 1>

upper bound: 0.01
actual:      0.5

Assert.IsLessThan(0.01, Vector4D.GetError(new Vector4D(red, 0, 0, 1), pixels[30 * Width + 30]))
  Stack Trace:
     at XenoAtom.Drawing.Vulkan.Tests.FilterGraphRenderingTests.<TinyAndHugeNumbers_KeepTheirMeaning>g__Check|23_0(Single red, LayerFilter filter, <>c__DisplayClass23_0&) in src\XenoAtom.Drawing.Vulkan.Tests\FilterGraphRenderingTests.cs:line 432
   at XenoAtom.Drawing.Vulkan.Tests.FilterGraphRenderingTests.TinyAndHugeNumbers_KeepTheirMeaning(PainterKind kind) in src\XenoAtom.Drawing.Vulkan.Tests\FilterGraphRenderingTests.cs:line 424
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on AMD Radeon RX 7600 XT, driver AMD proprietary driver 2026.04.17 (LLPC)
```

### 2.10 `DisplayP3_BecomesSrgb (R8_G8_B8_A8_UNorm,EncodedSrgb)`

#### Full suite

```text
  Failed DisplayP3_BecomesSrgb (R8_G8_B8_A8_UNorm,EncodedSrgb) [1 ms]
  Error Message:
   Assertion failed. Expected values to be equal within tolerance.
100, 80, 80, 1, 1

expected: 159.61475304348673
actual:   159
delta:    0.6

Assert.AreEqual(ColorReference.Encode(Math.Clamp(expected[i], 0, 1)) * 255, actual, <delta>)
  Stack Trace:
     at Microsoft.VisualStudio.TestTools.UnitTesting.Assert.AssertNonGenericAreEqualInterpolatedStringHandler.<>c__DisplayClass5_0.<.ctor>b__0(String userMessage, String expectedExpression, String actualExpression)
   at XenoAtom.Drawing.Vulkan.Tests.ImageRenderingTests.DisplayP3_BecomesSrgb(PixelFormat format, BlendSpace blendSpace) in src\XenoAtom.Drawing.Vulkan.Tests\ImageRenderingTests.cs:line 172
   at InvokeStub_ImageRenderingTests.DisplayP3_BecomesSrgb(Object, Span`1)
   at System.Reflection.RuntimeMethodInfo.Invoke(Object obj, BindingFlags invokeAttr, Binder binder, Object[] parameters, CultureInfo culture)
```

#### Isolated rerun

```text
  Failed DisplayP3_BecomesSrgb (R8_G8_B8_A8_UNorm,EncodedSrgb) [1 s]
  Error Message:
   Assertion failed. Expected values to be equal within tolerance.
100, 80, 80, 1, 1

expected: 159.61475304348673
actual:   159
delta:    0.6

Assert.AreEqual(ColorReference.Encode(Math.Clamp(expected[i], 0, 1)) * 255, actual, <delta>)
  Stack Trace:
     at Microsoft.VisualStudio.TestTools.UnitTesting.Assert.AssertNonGenericAreEqualInterpolatedStringHandler.<>c__DisplayClass5_0.<.ctor>b__0(String userMessage, String expectedExpression, String actualExpression)
   at XenoAtom.Drawing.Vulkan.Tests.ImageRenderingTests.DisplayP3_BecomesSrgb(PixelFormat format, BlendSpace blendSpace) in src\XenoAtom.Drawing.Vulkan.Tests\ImageRenderingTests.cs:line 172
   at System.Reflection.MethodBaseInvoker.InterpretedInvoke_Method(Object obj, IntPtr* args)
   at System.Reflection.MethodBaseInvoker.InvokeDirectByRefWithFewArgs(Object obj, Span`1 copyOfArgs, BindingFlags invokeAttr)
  Standard Output Messages:
 All tests run on AMD Radeon RX 7600 XT, driver AMD proprietary driver 2026.04.17 (LLPC)
 The largest error of a texture with 8 bits: 0.304 of a step
```
