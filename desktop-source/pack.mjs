import { existsSync } from 'node:fs';
import { cp, mkdir, mkdtemp, readFile, rm, stat, writeFile } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { packager } from '@electron/packager';
import { flipFuses, FuseV1Options, FuseVersion } from '@electron/fuses';

const desktop = path.dirname(fileURLToPath(import.meta.url));
const project = path.dirname(desktop);
const { version } = JSON.parse(await readFile(path.join(desktop, 'package.json'), 'utf8'));
const artifacts = path.join(project, 'artifacts');
const platform = process.argv[2];
if (!['linux', 'win32'].includes(platform)) throw new Error('Expected linux or win32');
const linux = platform === 'linux';
const binary = linux ? 'OmniDesk.Backend' : 'OmniDesk.Backend.exe';
const packedBackend = path.join(artifacts, linux ? 'backend-linux-x64' : 'backend-win-x64', binary);
const extraResources = process.env.OMNISLIV_EXTRA_RESOURCES ? path.resolve(process.env.OMNISLIV_EXTRA_RESOURCES) : null;
const boosterSource = !linux && process.env.OMNISLIV_BOOSTER_CORE;
const outputDirectory = path.join(artifacts, 'desktop', version, ...(boosterSource ? ['camera-booster'] : []));
await stat(packedBackend);
await mkdir(artifacts, { recursive: true });
const resources = await mkdtemp(path.join(artifacts, 'pack-resources-'));

// Компонент виртуальной камеры лежит в vendor/ и попадает в сборку всегда.
// Полный набор бинарников из дистрибутива OmniDesk можно подключить через OMNISLIV_EXTRA_RESOURCES.
const CAMERA_DLLS = ['OmniDeskVCam.dll', 'OmniDeskVCam32.dll'];
const cameraSources = [
  extraResources && path.join(extraResources, 'backend'),
  path.join(desktop, 'vendor', 'backend'),
].filter(Boolean);

async function copyCameraComponents(backend) {
  for (const file of CAMERA_DLLS) {
    const source = cameraSources.map((dir) => path.join(dir, file)).find((candidate) => existsSync(candidate));
    if (!source) {
      if (boosterSource) throw new Error(`Не найден файл виртуальной камеры: ${file}`);
      console.warn(`[pack] не найден ${file}: виртуальная камера не будет работать`);
      continue;
    }
    await cp(source, path.join(backend, file));
  }
}

async function copyOptionalResources(backend) {
  const extra = [];
  const apk = process.env.OMNISLIV_ANDROID_APK || path.join(artifacts, 'android', 'OmniSliv-Android.apk');
  if (process.env.OMNISLIV_ANDROID_APK || existsSync(apk)) {
    const mobile = path.join(resources, 'mobile');
    await mkdir(mobile);
    await cp(apk, path.join(mobile, 'OmniDesk.apk'));
    extra.push(mobile);
  }
  if (boosterSource) {
    const target = path.join(resources, 'booster-core');
    await mkdir(target);
    for (const file of ['booster-core.exe', 'VERSION']) {
      const source = path.join(boosterSource, file);
      const info = await stat(source);
      if (!info.isFile() || !info.size) throw new Error('Пустой или недопустимый компонент: ' + source);
      await cp(source, path.join(target, file));
    }
    return [...extra, target];
  }
  if (!extraResources) return extra;
  const runtimes = path.join(extraResources, 'backend', 'runtimes');
  if (existsSync(runtimes)) {
    await cp(runtimes, path.join(backend, 'runtimes'), { recursive: true });
  }
  for (const folder of ['booster-core', 'mobile']) {
    if (folder === 'mobile' && extra.includes(path.join(resources, folder))) continue;
    const original = path.join(extraResources, folder);
    if (!existsSync(original)) continue;
    const target = path.join(resources, folder);
    await cp(original, target, { recursive: true });
    extra.push(target);
  }
  return extra;
}

try {
  const backend = path.join(resources, 'backend');
  await mkdir(backend);
  await cp(packedBackend, path.join(backend, binary));
  if (linux) {
    for (const lib of ['libe_sqlite3.so', 'libonnxruntime.so', 'libonnxruntime_providers_shared.so']) {
      await cp(path.join(path.dirname(packedBackend), lib), path.join(backend, lib));
    }
  } else {
    await copyCameraComponents(backend);
  }
  const extra = linux ? [] : await copyOptionalResources(backend);

  const [output] = await packager({
    name: 'OmniSliv',
    appBundleId: 'OmniSliv.Desktop',
    dir: desktop,
    out: outputDirectory,
    platform,
    arch: 'x64',
    electronVersion: '45.6.1',
    icon: linux ? undefined : path.join(desktop, 'assets', 'icon.ico'),
    asar: { unpack: '**/*.{node,dll,exe}' },
    afterCopy: [async ({ buildPath }) => {
      const file = path.join(buildPath, 'package.json');
      const pkg = JSON.parse(await readFile(file, 'utf8'));
      pkg.releaseTag = process.env.GITHUB_REF_TYPE === 'tag' ? process.env.GITHUB_REF_NAME : 'v' + version;
      await writeFile(file, JSON.stringify(pkg));
    }],
    ignore: [
      /^\/pack\.mjs$/,
      /^\/vendor\//,
      new RegExp('^/node_modules/koffi/build/koffi/(?!' + platform + '_x64(?:/|$))'),
      /^\/electron\/server-config\.js$/,
      /^\/renderer\/(?:js\/)?license\.(?:js|html)$/,
    ],
    extraResource: [backend, ...extra],
    overwrite: true,
  });

  const executable = path.join(output, linux ? 'OmniSliv' : 'OmniSliv.exe');
  for (const file of linux ? [] : CAMERA_DLLS) {
    const bundled = path.join(output, 'resources', 'backend', file);
    if (!existsSync(bundled)) {
      console.warn(`[pack] в сборке нет ${file}: виртуальная камера будет показывать «не найден компонент»`);
    }
  }
  await flipFuses(executable, {
    version: FuseVersion.V1,
    [FuseV1Options.RunAsNode]: false,
    [FuseV1Options.EnableNodeOptionsEnvironmentVariable]: false,
    [FuseV1Options.EnableNodeCliInspectArguments]: false,
    ...(!linux && { [FuseV1Options.EnableEmbeddedAsarIntegrityValidation]: true }),
    [FuseV1Options.OnlyLoadAppFromAsar]: true,
  });
  console.log(executable);
} finally {
  if (path.dirname(path.resolve(resources)) === path.resolve(artifacts)) {
    await rm(resources, { recursive: true, force: true });
  }
}
