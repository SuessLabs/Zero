# Zero

Zero is a toolchain for writing, building, and debugging low-level programs in Zero Assembly (ZASM). Start with Zero IDE for a graphical editor and debugger, or use ZeroCompiler from a terminal.

## Downloads

| Tool | Use it for | Download |
| --- | --- | --- |
| Zero IDE | Editing, building, running, and debugging ZASM in a graphical interface. The Windows setup includes the compiler. | [Zero IDE releases](https://github.com/SuessLabs/Zero.Ide/releases) |
| ZeroCompiler | Compiling and running ZASM from a terminal or build script with the standalone Zero CLI. | [ZeroCompiler releases](https://github.com/SuessLabs/ZeroCompiler/releases) |

## Zero IDE add-ins

[Browse the add-in store](https://suesslabs.github.io/Zero/) or [submit a package](addins/README.md).

## Getting Started

### Use Zero IDE

1. Download and run the Windows x64 installer from the [latest Zero IDE release](https://github.com/SuessLabs/Zero.Ide/releases/latest).
2. Create and save a file named `hello.zasm` using the [Hello, Zero Assembly example](https://suesslabs.github.io/ZeroCompiler/zasm/zasm-01-05-hello-zero-assembly.html).
3. In Zero IDE, choose **Build > Run Without Debugging** to build and launch your program.

### Use the command line

Download the Windows portable archive from the [latest ZeroCompiler release](https://github.com/SuessLabs/ZeroCompiler/releases/latest) and extract it. In PowerShell, open the extracted folder and run the included sample:

```powershell
.\zero.exe run .\samples\Windows\win-cli-01-hello-using.zasm
```

This builds and runs the sample, which prints `Hello Zero!`.

## Documentation

- [Zero Assembly Programmer's Guide](https://suesslabs.github.io/ZeroCompiler/zasm/) covers ZASM syntax, examples, and compiler usage.
- [Zero IDE documentation](https://suesslabs.github.io/Zero.Ide/) covers installation, building, and debugging.

The tools are developed and released in their own repositories. Visit [Zero IDE](https://github.com/SuessLabs/Zero.Ide) or [ZeroCompiler](https://github.com/SuessLabs/ZeroCompiler) for source code and issues.
