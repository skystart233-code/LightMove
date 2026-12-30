// Builds the Rust x64 development preview from a prepared 0.6.0 build.
import { spawnSync } from 'node:child_process';
import { copyFileSync, existsSync, mkdirSync, readdirSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const repo = fileURLToPath(new URL('../', import.meta.url));
const args = process.argv.slice(2);
if (args.some(arg => arg !== '--app-only')) throw new Error('Usage: node rust/build.mjs [--app-only]');

const staging = join(repo, 'artifacts', 'LightMove-0.7.0-preview');
const app = join(staging, 'app');
const temp = join(staging, 'temp');
const build = join(staging, 'build');
for (const path of [app, temp, build]) mkdirSync(path, { recursive: true });

const prepared = resolve(process.env.LIGHTMOVE_PREPARED_APP || join(repo, 'artifacts', 'LightMove-0.6.0', 'app'));
const resources = resolve(process.env.LIGHTMOVE_BUILD_RESOURCES || join(repo, 'artifacts', 'zh-CN-build'));
const bundledRustc = join(repo, 'artifacts', 'rust-check', 'rustup', 'toolchains', 'stable-x86_64-pc-windows-msvc', 'bin', 'rustc.exe');
const rustc = process.env.LIGHTMOVE_RUSTC || (existsSync(bundledRustc) ? bundledRustc : 'rustc.exe');
const system = process.env.SystemRoot || 'C:\\Windows';
const dotnet = process.env.LIGHTMOVE_DOTNET || join(process.env.ProgramFiles || 'C:\\Program Files', 'dotnet', 'dotnet.exe');
const compilerEnv = { ...process.env, TEMP: temp, TMP: temp, DOTNET_CLI_TELEMETRY_OPTOUT: '1' };

function run(program, programArgs, capture = false) {
    const result = spawnSync(program, programArgs, {
        cwd: repo, env: compilerEnv, encoding: 'utf8', stdio: capture ? 'pipe' : 'inherit',
        windowsHide: true,
    });
    if (result.error) throw result.error;
    if (result.status !== 0) {
        if (capture) process.stderr.write((result.stdout || '') + (result.stderr || ''));
        throw new Error(program + ' failed with exit code ' + result.status);
    }
    return result.stdout;
}

function copy(relative) {
    const target = join(app, relative);
    mkdirSync(dirname(target), { recursive: true });
    copyFileSync(join(prepared, relative), target);
}

const sdk = run(dotnet, ['--list-sdks'], true).trim().split(/\r?\n/).pop()?.match(/^(\S+)\s+\[(.+)]$/);
if (!sdk) throw new Error('.NET SDK is required.');
const csc = join(sdk[2], sdk[1], 'Roslyn', 'bincore', 'csc.dll');
const referenceRoot = join(process.env['ProgramFiles(x86)'] || 'C:\\Program Files (x86)', 'Reference Assemblies',
    'Microsoft', 'Framework', '.NETFramework', 'v4.7.2');
const frameworks = [
    'mscorlib', 'System', 'System.Core', 'System.Windows.Forms', 'System.Windows.Forms.DataVisualization',
    'System.Drawing', 'System.Xml', 'System.Xml.Linq', 'System.Data', 'System.Data.DataSetExtensions',
    'Microsoft.CSharp', 'System.Deployment', 'System.Net.Http', 'System.Configuration',
    'System.Runtime.Serialization', 'System.Management', 'System.ServiceProcess',
];

function sources(root) {
    const result = [];
    for (const entry of readdirSync(root, { withFileTypes: true })) {
        if (entry.isDirectory() && !['obj', 'bin'].includes(entry.name.toLowerCase()))
            result.push(...sources(join(root, entry.name)));
        if (entry.isFile() && entry.name.endsWith('.cs')) result.push(join(root, entry.name));
    }
    return result.sort();
}

for (const name of [
    'wrapper.dll', 'Newtonsoft.Json.dll', 'writer.exe', 'installer.exe', 'uninstaller.exe',
    'VC_redist.x64.exe', 'LICENSE', 'driver/rawaccel.sys',
]) copy(name);

console.log('Building Rust curve core');
run(rustc, [
    '--edition=2021', '--crate-type=cdylib', '--crate-name=lightmove_core', '--target=x86_64-pc-windows-msvc',
    '--remap-path-prefix', repo + '=LightMove/', '--remap-path-prefix', run(rustc, ['--print', 'sysroot'], true).trim() + '=/rust',
    '-C', 'opt-level=3', '-C', 'panic=abort', '-C', 'target-feature=+crt-static',
    'rust/src/lib.rs', '-o', join(app, 'lightmove_core.dll'),
]);
const rustTests = join(build, 'lightmove_core_tests.exe');
run(rustc, ['--edition=2021', '--test', '--crate-name=lightmove_core', '--target=x86_64-pc-windows-msvc',
    'rust/src/lib.rs', '-o', rustTests]);
run(rustTests, []);

console.log('Building Windows desktop host');
const grapherResources = ['grapher.AboutBox.resources', 'grapher.Properties.Resources.resources', 'grapher.RawAcceleration.resources'];
for (const name of grapherResources) {
    if (!existsSync(join(resources, name))) throw new Error('Prepare the .NET resources with build-zh-CN.ps1 first. Missing ' + name);
}
const response = join(build, 'app.rsp');
const desktop = join(app, 'rawaccel.exe');
const cscArgs = [
    '/nologo', '/nostdlib+', '/target:winexe', '/platform:x64', '/langversion:7.3', '/codepage:65001',
    '/optimize+', '/deterministic+', '/define:LIGHTMOVE_RUST', '/out:"' + desktop + '"',
    '/win32icon:"' + join(repo, 'grapher', 'lightmove.ico') + '"',
    '/win32manifest:"' + join(repo, 'grapher', 'app.manifest') + '"',
    ...frameworks.map(name => '/reference:"' + join(referenceRoot, name + '.dll') + '"'),
    ...['wrapper.dll', 'Newtonsoft.Json.dll'].map(name => '/reference:"' + join(app, name) + '"'),
    ...grapherResources.map(name => '/resource:"' + join(resources, name) + '",' + name),
    ...sources(join(repo, 'grapher')).map(path => '"' + path + '"'),
];
writeFileSync(response, '\uFEFF' + cscArgs.join('\r\n'), 'utf8');
run(dotnet, [csc, '/noconfig', '@' + response]);
copyFileSync(desktop, join(app, 'LightMove.CursorGuard.exe'));
copyFileSync(join(repo, 'grapher', 'App.config'), desktop + '.config');

if (!args.includes('--app-only')) {
    console.log('Packaging offline EXE');
    run(join(system, 'System32', 'WindowsPowerShell', 'v1.0', 'powershell.exe'), [
        '-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File',
        join(repo, 'packaging', 'build-lightmove.ps1'), '-AppBuildDirectory', app,
        '-OutputFile', join(staging, 'LightMove-0.7.0-preview-windows-x64.exe'), '-RustPreview',
    ]);
}
console.log('Build complete in ' + staging);
