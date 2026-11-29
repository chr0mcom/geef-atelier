// All calls to ffmpeg. Nothing here decides anything.
import { spawnSync } from 'node:child_process';
import { basename, isAbsolute } from 'node:path';
import { errorLines } from '../../lib/ffmpeglog.mjs';

/** What went wrong, naming the files of the call by their names only: logs must not carry folders of this computer. */
function failure(tool, status, stderr, args) {
  let text = errorLines(String(stderr ?? ''));
  for (const path of args.filter((arg) => isAbsolute(String(arg)))) text = text.replaceAll(path, basename(path));
  const files = args.filter((arg, i) => args[i - 1] === '-i').map((path) => basename(String(path))).join(', ');
  return new Error(`${tool} failed (${status}) reading ${files}:\n${text}`);
}

function check(result, args) {
  if (result.error) throw new Error(`ffmpeg could not be started (${result.error.code}). Is it installed and on the path?`);
  if (result.status !== 0) throw failure('ffmpeg', result.status, result.stderr, args);
}

export function ffmpeg(args) {
  const result = spawnSync('ffmpeg', ['-hide_banner', '-nostdin', '-nostats', '-y', ...args], { encoding: 'utf8', maxBuffer: 64 << 20 });
  check(result, args);
  return result.stderr;
}

/** ffmpeg writing its result to standard output; a failure is reported like any other, without the command line. */
function readOutput(args, options) {
  const result = spawnSync('ffmpeg', ['-v', 'error', '-nostdin', ...args], { maxBuffer: 256 << 20, ...options });
  check(result, args);
  return result.stdout;
}

/** Length from the decoded samples; the MP3 header only estimates it. */
export function decodedSeconds(path) {
  const pcm = readOutput(['-i', path, '-map', '0:a:0', '-ac', '1', '-ar', '48000', '-f', 's16le', '-']);
  return pcm.length / 2 / 48000;
}

/**
 * The silences as measured values on standard output. With `-v error` ffmpeg prints nothing about the file there, so no tag of a
 * recording can pose as a measurement.
 */
export const silenceReport = (path, noiseDb, minSilence) => readOutput(['-i', path, '-map', '0:a:0',
  '-af', `silencedetect=noise=${noiseDb}dB:d=${minSilence},ametadata=mode=print:file=-`, '-f', 'null', '-'], { encoding: 'utf8' });

/** Integrated loudness and true peak of the audio of a file (EBU R128). */
export function loudness(path) {
  const report = ffmpeg(['-i', path, '-map', '0:a:0', '-af', 'ebur128=peak=true', '-f', 'null', '-']);
  const summary = report.slice(report.lastIndexOf('Summary:'));
  return {
    integrated: Number(summary.match(/I:\s+(-?[0-9.]+) LUFS/)[1]),
    range: Number(summary.match(/LRA:\s+(-?[0-9.]+) LU/)[1]),
    truePeak: Number(summary.match(/Peak:\s+(-?[0-9.]+|-inf) dBFS/)[1]),
  };
}

/** Peak level of a stretch of a file in dBFS. */
export function peakDb(path, from, length) {
  const report = ffmpeg(['-i', path, '-map', '0:a:0', '-af', `atrim=${from}:${from + length},volumedetect`, '-f', 'null', '-']);
  return Number(report.match(/max_volume: (-?[0-9.]+) dB/)?.[1] ?? -91);
}

/** Output options that keep tags, chapters and cover art of a source out of every file we write. */
export const CLEAN = ['-vn', '-map_metadata', '-1', '-map_chapters', '-1', '-fflags', '+bitexact', '-flags:a', '+bitexact',
  '-id3v2_version', '0', '-write_id3v1', '0'];
