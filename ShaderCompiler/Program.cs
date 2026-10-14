using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// Compiles an HLSL effect (.fx) into the fx_2_0 bytecode tModLoader loads as .fxc.
// Uses d3dcompiler_47.dll, which ships with Windows, so no DirectX SDK is required.
//
// Usage: ShaderCompiler <input.fx> [output.fxc]

if (args.Length < 1)
{
	Console.Error.WriteLine("Usage: ShaderCompiler <input.fx> [output.fxc]");
	return 2;
}

string input = Path.GetFullPath(args[0]);
string output = args.Length > 1 ? Path.GetFullPath(args[1]) : Path.ChangeExtension(input, ".fxc");

byte[] source = File.ReadAllBytes(input);
int hr = Native.D3DCompile(source, (UIntPtr)source.Length, input, IntPtr.Zero, IntPtr.Zero, null, "fx_2_0", 0, 0, out IntPtr code, out IntPtr errors);

if (errors != IntPtr.Zero)
{
	string message = Encoding.ASCII.GetString(Blob.Read(errors)).TrimEnd('\0');

	if (!string.IsNullOrWhiteSpace(message))
	{
		Console.Error.WriteLine(message);
	}

	Blob.Release(errors);
}

if (hr < 0 || code == IntPtr.Zero)
{
	Console.Error.WriteLine($"Compilation failed (HRESULT 0x{hr:X8})");
	return 1;
}

File.WriteAllBytes(output, Blob.Read(code));
Blob.Release(code);
Console.WriteLine($"Compiled {Path.GetFileName(input)} -> {output}");
return 0;

static class Native
{
	[DllImport("d3dcompiler_47.dll", CharSet = CharSet.Ansi)]
	public static extern int D3DCompile(
		byte[] srcData,
		UIntPtr srcDataSize,
		string sourceName,
		IntPtr defines,
		IntPtr include,
		string entryPoint,
		string target,
		uint flags1,
		uint flags2,
		out IntPtr code,
		out IntPtr errorMsgs);
}

// ID3DBlob is called through its vtable directly: slot 2 Release, slot 3
// GetBufferPointer, slot 4 GetBufferSize.
static unsafe class Blob
{
	public static byte[] Read(IntPtr blob)
	{
		IntPtr* vtable = *(IntPtr**)blob;
		var getPointer = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr>)vtable[3];
		var getSize = (delegate* unmanaged[Stdcall]<IntPtr, UIntPtr>)vtable[4];

		var bytes = new byte[(int)getSize(blob)];
		Marshal.Copy(getPointer(blob), bytes, 0, bytes.Length);
		return bytes;
	}

	public static void Release(IntPtr blob)
	{
		IntPtr* vtable = *(IntPtr**)blob;
		var release = (delegate* unmanaged[Stdcall]<IntPtr, uint>)vtable[2];
		release(blob);
	}
}
