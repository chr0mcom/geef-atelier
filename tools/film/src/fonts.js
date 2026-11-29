// The application's own fonts. A font that fails to load stops the render, so no fallback face can slip into the film.
import { useEffect, useState } from 'react';
import { cancelRender, continueRender, delayRender, staticFile } from 'remotion';
import theme from './generated/theme.json';

export function useFonts() {
  const [ready, setReady] = useState(false);
  const [handle] = useState(() => delayRender('fonts'));
  useEffect(() => {
    const faces = theme.faces.map((f) => new FontFace(f.family, `url(${staticFile(`generated/fonts/${f.file}`)})`,
      { weight: f.weight, style: f.style }));
    Promise.all(faces.map((face) => face.load().then((loaded) => document.fonts.add(loaded))))
      .then(() => { setReady(true); continueRender(handle); })
      .catch((error) => cancelRender(error));
  }, [handle]);
  return ready;
}
