// Geometry in pixels of the 1920 x 1080 frame. The film plays about 720 px wide on the page: nothing is set below 26 px.

export const MARGIN = 64;
export const FRAME_WIDTH = 1920;

export const SIZE = {
  caption: 46, closing: 76, emailClose: 46, request: 40, email: 36, question: 44, answer: 34, cardTitle: 34,
  flagNote: 30, mark: 30, report: 30, note: 28, texture: 26, counter: 96, counterFrom: 44, address: 36, wordmark: 56,
};

export const CAPTION_BOX = { x: MARGIN, y: 958, w: 1792, h: 82 };

/** The sheet in its four layouts. `text` and `notes` are the widths of its two columns. */
export const SHEET = {
  draft: { x: 260, y: 40, w: 1400, h: 900, padX: 40, padY: 34, text: 956, gap: 24, notes: 340, font: SIZE.email },
  review: { x: 64, y: 40, w: 1400, h: 900, padX: 40, padY: 34, text: 956, gap: 24, notes: 340, font: SIZE.email },
  close: { x: 64, y: 40, w: 1400, h: 900, padX: 52, padY: 46, text: 1296, gap: 0, notes: 0, font: SIZE.emailClose },
  result: { x: 64, y: 40, w: 1020, h: 900, padX: 48, padY: 46, text: 924, gap: 0, notes: 0, font: SIZE.email },
};

export const REQUEST = { x: 260, y: 96, w: 1400, h: 172 };
export const BUBBLE = { x: 260, y: 300, w: 1400, h: 640 };
export const CARD = { x: 360, y: 312, w: 1200, h: 610 };
export const RAIL = { x: 1488, y: 40, w: 368, h: 900, markTop: 222, markH: 138, markGap: 24 };
export const COUNTER = { x: 1520, y: 360, w: 336, h: 300 };
export const REPORT = { x: 1128, y: 40, w: 728, h: 478 };
export const OPEN_POINTS = { x: 1128, y: 542, w: 728, h: 398 };
