import { spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { copyFileSync, mkdtempSync, readFileSync, statSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const repo = fileURLToPath(new URL('../', import.meta.url));
const build = join(repo, 'artifacts', 'LightMove-0.7.0-preview');
const app = join(build, 'app');
const options = new Set(process.argv.slice(2));
if ([...options].some(x => x !== '--home' && x !== '--timeout')) throw new Error('Usage: node rust/check.mjs [--home] [--timeout]');
if (options.has('--timeout')) options.add('--home');
const executable = join(build, 'LightMove-0.7.0-preview-windows-x64.exe');
const extracted = mkdtempSync(join(build, 'extract-check-'));
const checkRoot = mkdtempSync(join(build, 'core-parity-'));
const childEnv = { ...process.env, TEMP: checkRoot, TMP: checkRoot };

function run(program, args, cwd, timeout = 20000) {
    const command = spawnSync(program, args, { cwd, env: childEnv, windowsHide: true, encoding: 'utf8', timeout });
    if (command.error) throw command.error;
    if (command.status !== 0) throw new Error(program + ': ' + command.stdout + command.stderr + ' (' + command.status + ')');
    return command.stdout;
}

run(executable, ['--extract-only', extracted], extracted);
const digest = path => createHash('sha256').update(readFileSync(path)).digest('hex');
for (const [bundled, source] of [
    ['lightmove_core.dll', join(app, 'lightmove_core.dll')],
    ['LightMove.exe', join(app, 'rawaccel.exe')],
    ['VC_redist.x64.exe', join(app, 'VC_redist.x64.exe')],
    ['driver/rawaccel.sys', join(app, 'driver', 'rawaccel.sys')],
    ['LICENSE', join(repo, 'LICENSE')],
    ['third-party/ShakeToFindCursor/LICENSE', join(repo, 'third-party', 'ShakeToFindCursor', 'LICENSE')],
    ['third-party/Newtonsoft.Json/LICENSE.md', join(repo, 'third-party', 'Newtonsoft.Json', 'LICENSE.md')],
    ['third-party/Microsoft.VCRedist/NOTICE.md', join(repo, 'third-party', 'Microsoft.VCRedist', 'NOTICE.md')],
]) {
    if (digest(join(extracted, bundled)) !== digest(source)) throw new Error('Payload mismatch: ' + bundled);
}
console.log('PASS: 8 extracted payload hashes match.');
for (const name of ['LightMove.exe', 'lightmove_core.dll']) {
    const bytes = readFileSync(join(extracted, name));
    for (const location of [repo, process.env.USERPROFILE].filter(Boolean)) {
        for (const encoding of ['utf8', 'utf16le']) {
            if (bytes.includes(Buffer.from(location, encoding))) throw new Error('Local path embedded in ' + name);
        }
    }
}
console.log('PASS: no local workspace or profile path in the desktop host or Rust DLL.');
const pinnedDriver = '8a62c4deef2774b43a7363b352eda79897533a1080c9c26ffeff0559e43358d7';
if (digest(join(extracted, 'driver', 'rawaccel.sys')) !== pinnedDriver) throw new Error('Unexpected Raw Accel driver');

copyFileSync(join(extracted, 'LightMove.exe'), join(extracted, 'rawaccel.exe'));
copyFileSync(join(extracted, 'LightMove.exe.config'), join(extracted, 'rawaccel.exe.config'));
const dotnet = process.env.LIGHTMOVE_DOTNET || join(process.env.ProgramFiles || 'C:\\Program Files', 'dotnet', 'dotnet.exe');
const sdk = run(dotnet, ['--list-sdks'], repo).trim().split(/\r?\n/).pop()?.match(/^(\S+)\s+\[(.+)]$/);
if (!sdk) throw new Error('.NET SDK is required.');
const source = readFileSync(join(repo, 'grapher', 'CurveEditing', 'CurveModel.cs'), 'utf8');
const legacy = join(checkRoot, 'LegacyCurveModel.cs');
writeFileSync(legacy, source.replace('namespace grapher.CurveEditing', 'namespace LightMoveReference')
    .replace(/#if !LIGHTMOVE_RUST\r?\n([\s\S]+?)#else[\s\S]+?#endif\r?\n/, '$1'), 'utf8');
const args = readFileSync(join(build, 'build', 'app.rsp'), 'utf8').split(/\r?\n/).filter(line => line.startsWith('/reference:'))
    .map(line => /(?:wrapper|Newtonsoft\.Json)\.dll"$/i.test(line) ?
        '/reference:"' + join(extracted, line.split('\\').pop().slice(0, -1)) + '"' : line);
const harness = join(extracted, 'CurveParity.exe');
const rsp = join(checkRoot, 'qa.rsp');
args.push('/nologo', '/nostdlib+', '/target:exe', '/platform:x64', '/langversion:7.3', '/codepage:65001',
    '/out:"' + harness + '"', '/reference:"' + join(extracted, 'rawaccel.exe') + '"',
    '"' + legacy + '"', '"' + join(repo, 'rust', 'qa', 'CurveParity.cs') + '"');
writeFileSync(rsp, '\uFEFF' + args.join('\r\n'), 'utf8');
run(dotnet, [join(sdk[2], sdk[1], 'Roslyn', 'bincore', 'csc.dll'), '/noconfig', '@' + rsp], checkRoot);
console.log(run(harness, [], extracted).trim());
if (options.has('--home')) {
    const baseArgs = args.filter(line => line.startsWith('/reference:') || line.startsWith('/nostdlib') ||
        line.startsWith('/target:') || line.startsWith('/platform:') || line.startsWith('/langversion:') ||
        line.startsWith('/codepage:') || line === '/nologo');
    const home = join(extracted, 'HomeAcceptance.exe');
    const homeRsp = join(checkRoot, 'home.rsp');
    baseArgs.push('/out:"' + home + '"', '/win32manifest:"' + join(repo, 'grapher', 'app.manifest') + '"',
        '"' + join(repo, 'rust', 'qa', 'HomeAcceptance.cs') + '"');
    writeFileSync(homeRsp, '\uFEFF' + baseArgs.join('\r\n'), 'utf8');
    copyFileSync(join(extracted, 'LightMove.exe.config'), home + '.config');
    console.log(run(dotnet, [join(sdk[2], sdk[1], 'Roslyn', 'bincore', 'csc.dll'), '/noconfig', '@' + homeRsp], checkRoot).trim());
    console.log(run(home, options.has('--timeout') ? [extracted, '--timeout'] : [extracted], extracted, 60000).trim());
    console.log('Home QA files in', extracted);
}
const signature = digest(executable);
writeFileSync(executable + '.sha256', signature + '  LightMove-0.7.0-preview-windows-x64.exe\n', 'ascii');
console.log('Offline EXE', statSync(executable).size, 'bytes', signature);
