# Shaders for Metal

This program writes `Shaders.br` and `Shaders.g.cs` of `src/XenoAtom.Drawing.Metal/Shaders/`, from the shaders in GLSL of `src/XenoAtom.Drawing.Gpu/Shaders/`. GLSL is the only source: never change what this program writes.

```sh
export VULKAN_SDK=~/VulkanSDK/1.4.309.0/macOS
dotnet run -c Release                      # writes the shaders
dotnet run -c Release -- --text /tmp/metal # and also each one as a file, to read it
```

- It needs macOS and the Vulkan SDK: `glslc` compiles GLSL to SPIR-V, and the library of SPIRV-Cross translates it to the language of Metal. The build and the tests of the library do not need either.
- **Run it after each change of a shader.** `Shaders.g.cs` has a hash of the files in GLSL, and a test fails when it is not the current one.
- The numbers of the buffers and textures are in `Program.cs`, and `Graphics/BindingTable.cs` of `XenoAtom.Drawing.Metal` has the same ones.
