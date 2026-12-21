$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'TestEnv.ps1')
Set-Location -LiteralPath $TestRootDir

$outDir = $TestOutDir
$extSrcDir = Join-Path $outDir 'ext_src'
$extPluginDir = Join-Path $outDir 'ext_plugins'
New-Item -ItemType Directory -Path $outDir -Force | Out-Null
New-Item -ItemType Directory -Path $extSrcDir -Force | Out-Null
if (Test-Path -LiteralPath $extPluginDir) {
    Remove-Item -LiteralPath $extPluginDir -Recurse -Force
}
New-Item -ItemType Directory -Path $extPluginDir -Force | Out-Null

$exe = Join-Path $TestRunDir '提效工具箱.exe'
if (-not (Test-Path -LiteralPath $exe)) {
    throw "缺少 $exe，请先运行 源码1.0\编译.ps1"
}

# 1. Copy runtime exe next to test harness so assembly resolution works cleanly
Copy-Item -LiteralPath $exe -Destination (Join-Path $outDir '提效工具箱.exe') -Force
Copy-ToolboxRuntimeAssets -DestDir $outDir
Copy-Item -LiteralPath (Join-Path $TestSrcDir 'app.config') -Destination (Join-Path $outDir 'PluginAiTest.exe.config') -Force

# 2. Generate synthetic valid external plugin DLL referencing 提效工具箱.exe
$validPluginCs = @'
using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Toolbox.Core;

namespace TestExtPlugin
{
    public sealed class EchoTool : IAiTool
    {
        public string Name { get { return "ext_echo"; } }
        public string Description { get { return "Echo text from external hot-plug DLL"; } }
        public string ParametersJsonSchema { get { return "{\"type\":\"object\",\"properties\":{\"text\":{\"type\":\"string\"}}}"; } }
        public AiToolSafety Safety { get { return AiToolSafety.ReadOnly; } }
        public string PluginKey { get { return "test_ext"; } }
        public AiConfirmationSpec BuildConfirmation(Dictionary<string, object> args) { return null; }
        public AiToolResult Execute(Dictionary<string, object> args, Action<string> progress, CancellationToken ct)
        {
            object t;
            string s = args != null && args.TryGetValue("text", out t) && t != null ? t.ToString() : "";
            return AiToolResult.Ok("ext_echo:" + s);
        }
    }

    public sealed class TestExt : IToolPlugin
    {
        private readonly PluginDescriptor _desc;
        public TestExt()
        {
            _desc = new PluginDescriptor
            {
                Key = "test_ext",
                Name = "测试扩展",
                Category = PluginCategory.External,
                Summary = "用于热插拔自检的测试扩展插件",
                Version = "1.0.0",
                Order = 99
            };
        }
        public PluginDescriptor Descriptor { get { return _desc; } }
        public void Initialize(IPluginHost host) { }
        public FrameworkElement CreateView() { return new TextBlock { Text = "TestExt" }; }
        public bool IsBusy { get { return false; } }
        public string StatusBadgeText { get { return ""; } }
        public bool CanAcceptFiles(string[] paths) { return false; }
        public void AcceptFiles(string[] paths) { }
        public IEnumerable<IAiTool> GetAiTools() { return new IAiTool[] { new EchoTool() }; }
        public void StopCurrentWork() { }
    }
}
'@
$validCsPath = Join-Path $extSrcDir 'TestExt.cs'
Set-Content -LiteralPath $validCsPath -Value $validPluginCs -Encoding UTF8

& $CscPath /nologo /platform:x64 /target:library /codepage:65001 `
    "/reference:$WpfDir/PresentationFramework.dll" `
    "/reference:$WpfDir/PresentationCore.dll" `
    "/reference:$WpfDir/WindowsBase.dll" `
    /reference:System.Xaml.dll `
    /reference:System.Core.dll `
    "/reference:$exe" `
    "/out:$(Join-Path $extPluginDir 'TestExt.dll')" `
    $validCsPath
if ($LASTEXITCODE -ne 0) { throw 'TestExt.dll 编译失败' }

# 3. Generate throwing external plugin DLL (constructor throws)
$throwPluginCs = @'
using System;
using System.Collections.Generic;
using System.Windows;
using Toolbox.Core;

namespace ThrowingExtPlugin
{
    public sealed class BrokenPlugin : IToolPlugin
    {
        public BrokenPlugin() { throw new InvalidOperationException("intentional test boom"); }
        public PluginDescriptor Descriptor { get { return new PluginDescriptor { Key = "broken", Name = "Broken" }; } }
        public void Initialize(IPluginHost host) { }
        public FrameworkElement CreateView() { return null; }
        public bool IsBusy { get { return false; } }
        public string StatusBadgeText { get { return ""; } }
        public bool CanAcceptFiles(string[] paths) { return false; }
        public void AcceptFiles(string[] paths) { }
        public IEnumerable<IAiTool> GetAiTools() { return new IAiTool[0]; }
        public void StopCurrentWork() { }
    }
}
'@
$throwCsPath = Join-Path $extSrcDir 'ThrowingExt.cs'
Set-Content -LiteralPath $throwCsPath -Value $throwPluginCs -Encoding UTF8

& $CscPath /nologo /platform:x64 /target:library /codepage:65001 `
    "/reference:$WpfDir/PresentationFramework.dll" `
    "/reference:$WpfDir/PresentationCore.dll" `
    "/reference:$WpfDir/WindowsBase.dll" `
    /reference:System.Xaml.dll `
    /reference:System.Core.dll `
    "/reference:$exe" `
    "/out:$(Join-Path $extPluginDir 'ThrowingExt.dll')" `
    $throwCsPath
if ($LASTEXITCODE -ne 0) { throw 'ThrowingExt.dll 编译失败' }

# 4. Write a corrupt non-DLL file to ensure BadImageFormatException is isolated
[System.IO.File]::WriteAllBytes((Join-Path $extPluginDir 'Corrupt.dll'), [byte[]](0xDE, 0xAD, 0xBE, 0xEF, 0x00, 0x01, 0x02, 0x03))

# 5. Compile PluginAiTest.exe referencing 提效工具箱.exe
$testExe = Join-Path $outDir 'PluginAiTest.exe'
& $CscPath /nologo /platform:x64 /target:exe /main:PluginAiTest /codepage:65001 /optimize+ `
    "/reference:$WpfDir/PresentationFramework.dll" `
    "/reference:$WpfDir/PresentationCore.dll" `
    "/reference:$WpfDir/WindowsBase.dll" `
    /reference:System.Xaml.dll `
    /reference:System.Core.dll `
    /reference:System.Net.Http.dll `
    /reference:System.Web.Extensions.dll `
    /reference:System.Security.dll `
    "/reference:$exe" `
    "/out:$testExe" `
    (Join-Path $PSScriptRoot 'PluginAiTest.cs')
if ($LASTEXITCODE -ne 0) { throw 'PluginAiTest.exe 编译失败' }

# 6. Run PluginAiTest.exe
& $testExe $outDir $extPluginDir
if ($LASTEXITCODE -ne 0) { throw "插件与AI测试失败 ($LASTEXITCODE)" }
