/**
 * 下载可选的「内置 FFmpeg」组件(LGPL 构建)。
 *
 * 来源:BtbN/FFmpeg-Builds 的 win64-lgpl-shared。
 *   为什么选 LGPL 版:含 GPL 组件(x264 等)的构建会让整个二进制受 GPL 约束;
 *   LGPL 版只有 LGPLv2.1+ 的库,可以和本项目的 MIT 许可一起分发。
 *   我们只把 ffmpeg.exe 当独立进程调用(不链接其库),随包附上许可证与来源即可。
 *
 * 输出:shell/vendor/ffmpeg/
 *   ffmpeg.exe、av*.dll 等运行必需文件、许可证文件(LICENSE / COPYING 开头)、SOURCE.txt(来源与校验)
 *
 * 用法:node tools/fetch-ffmpeg.mjs [--force]
 */

import { spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { createWriteStream, existsSync, mkdirSync, readdirSync, rmSync, statSync, writeFileSync, copyFileSync, readFileSync } from 'node:fs';
import { dirname, join, resolve, basename } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const projectRoot = resolve(here, '..');
const vendorDir = join(projectRoot, 'shell', 'vendor');
const targetDir = join(vendorDir, 'ffmpeg');
const workDir = join(vendorDir, '_fetch');
const force = process.argv.includes('--force');

const DOWNLOAD_URL = process.env.VD_FFMPEG_URL ||
  'https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-lgpl-shared.zip';

function mb(bytes) {
  return (bytes / 1024 / 1024).toFixed(1) + ' MiB';
}

if (existsSync(join(targetDir, 'ffmpeg.exe')) && !force) {
  console.log('[ffmpeg] 已存在内置组件(加 --force 可重新下载):' + join(targetDir, 'ffmpeg.exe'));
  process.exit(0);
}

mkdirSync(workDir, { recursive: true });
const zipPath = join(workDir, 'ffmpeg-lgpl-shared.zip');

function download(url, dest) {
  // 1) 优先 curl.exe(Windows 10+ 自带)。加 --ssl-no-revoke:有些机器吊销检查会失败。
  //    -C - 支持断点续传,失败重试。
  const viaCurl = spawnSync('curl.exe', [
    '--ssl-no-revoke', '-sS', '-L', '--retry', '5', '--retry-delay', '3', '--retry-all-errors',
    '-C', '-', '--max-time', '2400', '-o', dest, url,
  ], { stdio: 'inherit' });
  if (viaCurl.status === 0 && existsSync(dest) && statSync(dest).size > 1024 * 1024) return;

  // 2) 退回 .NET WebClient(比 PowerShell 5.1 的 Invoke-WebRequest -OutFile 快得多)
  for (const shell of ['powershell', 'pwsh']) {
    const probe = spawnSync(shell, ['-NoProfile', '-Command', 'exit 0']);
    if (probe.status !== 0) continue;
    const script = "(New-Object System.Net.WebClient).DownloadFile('" + url + "','" + dest + "')";
    const r = spawnSync(shell, ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-Command', script], { stdio: 'inherit' });
    if (r.status === 0 && existsSync(dest) && statSync(dest).size > 1024 * 1024) return;
  }
  throw new Error('下载失败:curl 与 WebClient 都未能完成');
}
function extractZip(zip, dest) {
  rmSync(dest, { recursive: true, force: true });
  mkdirSync(dest, { recursive: true });
  const candidates = ['pwsh', 'powershell'];
  for (const shell of candidates) {
    const probe = spawnSync(shell, ['-NoProfile', '-Command', 'exit 0']);
    if (probe.status !== 0) continue;
    const result = spawnSync(shell, [
      '-NoProfile', '-ExecutionPolicy', 'Bypass', '-Command',
      `Expand-Archive -LiteralPath '${zip}' -DestinationPath '${dest}' -Force`,
    ], { stdio: 'inherit' });
    if (result.status === 0) return;
    throw new Error('解压失败(PowerShell Expand-Archive 返回 ' + result.status + ')');
  }
  throw new Error('找不到 PowerShell 来解压 zip');
}

function walk(dir, out = []) {
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    const full = join(dir, entry.name);
    if (entry.isDirectory()) walk(full, out);
    else out.push(full);
  }
  return out;
}

console.log('[ffmpeg] 下载 LGPL 构建(Linux CI 也可运行,约 80 MiB):');
console.log('  ' + DOWNLOAD_URL);
download(DOWNLOAD_URL, zipPath);
const zipSha = createHash('sha256').update(readFileSync(zipPath)).digest('hex');
console.log(`  下载完成:${mb(statSync(zipPath).size)}  sha256=${zipSha.slice(0, 16)}…`);

const extractDir = join(workDir, 'extract');
extractZip(zipPath, extractDir);

const all = walk(extractDir);
const ffmpeg = all.find((f) => basename(f).toLowerCase() === 'ffmpeg.exe' && f.toLowerCase().includes('bin'));
if (!ffmpeg) throw new Error('解压后找不到 bin/ffmpeg.exe');
const binDir = dirname(ffmpeg);

rmSync(targetDir, { recursive: true, force: true });
mkdirSync(targetDir, { recursive: true });

// 只保留 ffmpeg.exe 和它依赖的 DLL(ffplay/ffprobe 不需要,省体积)
let copied = 0;
for (const entry of readdirSync(binDir, { withFileTypes: true })) {
  if (!entry.isFile()) continue;
  const lower = entry.name.toLowerCase();
  if (lower === 'ffmpeg.exe' || lower.endsWith('.dll')) {
    copyFileSync(join(binDir, entry.name), join(targetDir, entry.name));
    copied += 1;
  }
}
// 许可证:zip 根目录的 LICENSE*/COPYING*/README*
for (const file of all) {
  const lower = basename(file).toLowerCase();
  if (file === ffmpeg) continue;
  if (lower.startsWith('license') || lower.startsWith('copying') || lower === 'readme.txt') {
    try { copyFileSync(file, join(targetDir, basename(file))); } catch { /* ignore */ }
  }
}

writeFileSync(join(targetDir, 'SOURCE.txt'), [
  'FFmpeg (LGPL build) — bundled optional component',
  '',
  'Source URL : ' + DOWNLOAD_URL,
  'Source project: https://github.com/BtbN/FFmpeg-Builds',
  'Upstream   : https://ffmpeg.org/  (source: https://git.ffmpeg.org/ffmpeg.git)',
  'Variant    : win64-lgpl-shared  (no --enable-gpl components)',
  'Downloaded : ' + new Date().toISOString(),
  'Zip SHA256 : ' + zipSha,
  '',
  'This build is licensed under the GNU LGPL v2.1+ (see LICENSE file in this folder).',
  'It is invoked as a separate executable (not linked into VirtualDesk).',
  '',
].join('\r\n'), 'utf8');

rmSync(workDir, { recursive: true, force: true });

console.log(`[ffmpeg] 完成:${copied} 个文件 → ${targetDir}`);
const check = spawnSync(join(targetDir, 'ffmpeg.exe'), ['-hide_banner', '-version'], { encoding: 'utf8' });
console.log('  ' + (check.stdout || '').split(/\r?\n/)[0]);
