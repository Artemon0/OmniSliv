import { cp, mkdir, mkdtemp, readFile, rm, stat } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { packager } from '@electron/packager';
import { flipFuses, FuseV1Options, FuseVersion } from '@electron/fuses';

const desktop = path.dirname(fileURLToPath(import.meta.url));
const project = path.dirname(desktop);
const { version } = JSON.parse(await readFile(path.join(desktop, 'package.json'), 'utf8'));
const artifacts = path.join(project, 'artifacts');
const packedBackend = path.join(artifacts, 'backend-win-x64', 'OmniDesk.Backend.exe');
await stat(packedBackend);
await mkdir(artifacts, { recursive: true });
const resources = await mkdtemp(path.join(artifacts, 'pack-resources-'));

async function copyOptionalResources(source, backend) {
  if (!source) return [];
  const root = path.resolve(source);
  const extra = [];
  for (const file of ['OmniDeskVCam.dll', 'OmniDeskVCam32.dll', 'runtimes']) {
    const original = path.join(root, 'backend', file);
    await cp(original, path.join(backend, file), { recursive: true });
  }
  for (const folder of ['booster-core', 'mobile']) {
    const target = path.join(resources, folder);
    await cp(path.join(root, folder), target, { recursive: true });
    extra.push(target);
  }
  return extra;
}

try {
  const backend = path.join(resources, 'backend');
  await mkdir(backend);
  await cp(packedBackend, path.join(backend, 'OmniDesk.Backend.exe'));
  const extra = await copyOptionalResources(process.env.OMNISLIV_EXTRA_RESOURCES, backend);

  const [output] = await packager({
    name: 'OmniSliv',
    appBundleId: 'OmniSliv.Desktop',
    dir: desktop,
    out: path.join(artifacts, 'desktop', version),
    platform: 'win32',
    arch: 'x64',
    electronVersion: '45.6.1',
    icon: path.join(desktop, 'assets', 'icon.ico'),
    asar: { unpack: '**/*.{node,dll,exe}' },
    ignore: [/^\/pack-windows\.mjs$/, /^\/electron\/(?:updater|server-config)\.js$/, /^\/renderer\/(?:js\/)?license\.(?:js|html)$/],
    extraResource: [backend, ...extra],
    overwrite: true,
  });

  const executable = path.join(output, 'OmniSliv.exe');
  await flipFuses(executable, {
    version: FuseVersion.V1,
    [FuseV1Options.RunAsNode]: false,
    [FuseV1Options.EnableNodeOptionsEnvironmentVariable]: false,
    [FuseV1Options.EnableNodeCliInspectArguments]: false,
    [FuseV1Options.EnableEmbeddedAsarIntegrityValidation]: true,
    [FuseV1Options.OnlyLoadAppFromAsar]: true,
  });
  console.log(executable);
} finally {
  if (path.dirname(path.resolve(resources)) === path.resolve(artifacts)) {
    await rm(resources, { recursive: true, force: true });
  }
}
