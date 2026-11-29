// ffmpeg prints the tags of the files it reads. An error message shows only what ffmpeg itself said went wrong. Pure.

export const errorLines = (report, limit = 20) => report.split('\n')
  .filter((line) => /^\[|error|invalid|failed|no such|not found|unable|cannot/i.test(line) && !/^\s{2,}[^:]+:/.test(line))
  .slice(-limit).join('\n');
