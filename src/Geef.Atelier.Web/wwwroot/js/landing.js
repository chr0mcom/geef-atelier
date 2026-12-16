// The start page. Everything here is motion on top of a page that is complete without it: with no script, and for
// people who asked for less motion, every scene stands still in its end state.
(function () {
  'use strict';

  var reduced = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  if (reduced) document.body.setAttribute('data-static', '1');

  // "Pause motion": the hero and the bench repeat themselves beside text, so a reader can stop them. A scene that is
  // under way stops at its next beat and goes on from there. The two buttons (hero, bench) always say the same.
  var paused = false, waiting = [], onMotion = [];
  function wait(ms) {
    return new Promise(function (r) { setTimeout(function () { if (paused) waiting.push(r); else r(); }, ms); });
  }
  function pause(ms) { return new Promise(function (r) { setTimeout(r, ms); }); }
  function clamp(v, a, b) { return Math.max(a, Math.min(b, v)); }
  function all(root, sel) { return Array.prototype.slice.call(root.querySelectorAll(sel)); }

  var motionButtons = all(document, '.lp-motion');
  function setPaused(on) {
    paused = on;
    document.body.classList.toggle('lp-paused', on);
    motionButtons.forEach(function (b) { b.textContent = on ? 'Play motion' : 'Pause motion'; });
    if (!on) waiting.splice(0).forEach(function (r) { r(); });
    onMotion.forEach(function (f) { f(); });
  }
  if (!reduced) motionButtons.forEach(function (b) {
    b.hidden = false;
    b.addEventListener('click', function () { setPaused(!paused); });
  });

  // Scroll reveals — add .in when element crosses threshold
  var revealObs = new IntersectionObserver(function (entries) {
    entries.forEach(function (e) {
      if (e.isIntersecting) {
        e.target.classList.add('in');
        revealObs.unobserve(e.target);
      }
    });
  }, { threshold: 0.18 });

  document.querySelectorAll('.lp-reveal').forEach(function (el) {
    if (reduced) { el.classList.add('in'); } else { revealObs.observe(el); }
  });

  // Captions of the other language. The track element is replaced: changing only its src is not reliably
  // loaded again. Captions that were switched on stay on.
  function swapCaptions(video, lang) {
    var src = video.getAttribute('data-track-' + lang);
    var old = video.querySelector('track');
    if (!src || !old) return;
    var wasShowing = !!(old.track && old.track.mode === 'showing');
    var next = document.createElement('track');
    next.kind = 'captions';
    next.srclang = lang;
    next.label = video.getAttribute('data-track-label-' + lang) || lang;
    next.src = src;
    video.replaceChild(next, old);
    next.track.mode = wasShowing ? 'showing' : 'disabled';
  }

  // Film — click the poster overlay to start the film with sound
  var filmStage = document.querySelector('.lp-film-stage');
  if (filmStage) {
    var filmVideo = filmStage.querySelector('.lp-film-video');
    var filmPlay = filmStage.querySelector('.lp-film-play');
    if (filmVideo && filmPlay) {
      filmPlay.addEventListener('click', function () {
        filmStage.classList.add('playing');
        filmVideo.controls = true;   // reveal native controls only once playing
        filmVideo.play();
      });
      filmVideo.addEventListener('play', function () {
        filmStage.classList.add('playing');
        filmVideo.controls = true;
      });

      // Language toggle — swap source, poster and captions, reset to the poster state.
      // The buttons live in .lp-film-frame, a sibling wrapper above the stage.
      var filmScope = filmStage.closest('.lp-film-frame') || document;
      var langBtns = filmScope.querySelectorAll('.lp-film-lang');
      var filmSource = filmVideo.querySelector('source');
      langBtns.forEach(function (btn) {
        btn.addEventListener('click', function () {
          var lang = btn.getAttribute('data-lang');
          var src = filmVideo.getAttribute('data-src-' + lang);
          var poster = filmVideo.getAttribute('data-poster-' + lang);
          if (!src || btn.classList.contains('is-active')) return;

          var wasPlaying = !filmVideo.paused && !filmVideo.ended;
          filmVideo.pause();
          if (filmSource) filmSource.setAttribute('src', src);
          if (poster) filmVideo.setAttribute('poster', poster);
          swapCaptions(filmVideo, lang);
          filmVideo.load();

          langBtns.forEach(function (b) {
            var on = b === btn;
            b.classList.toggle('is-active', on);
            b.setAttribute('aria-pressed', on ? 'true' : 'false');
          });

          if (wasPlaying) {
            filmStage.classList.add('playing');
            filmVideo.controls = true;
            filmVideo.play();
          } else {
            filmStage.classList.remove('playing');
            filmVideo.controls = false;
          }
        });
      });
    }
  }

  // ---------------------------------------------------------------------------------------------------------------
  // Section reveals: the blocks of a section rise a little when they come into view. The class that hides them is set
  // here, so nothing is hidden without this script.
  if (!reduced) {
    var revealTargets = [];
    all(document, 'main > section:not(.lp-hero):not(.lp-close) > .lp-container').forEach(function (c) {
      Array.prototype.forEach.call(c.children, function (el) { if (!el.classList.contains('lp-flow')) revealTargets.push(el); });
    });
    all(document, '.lp-band .lp-split-head, .ex-flow > li, .cap, .aud').forEach(function (el) { revealTargets.push(el); });
    var rvObs = new IntersectionObserver(function (entries) {
      entries.forEach(function (e) {
        if (!e.isIntersecting) return;
        e.target.classList.add('in');
        rvObs.unobserve(e.target);
      });
    }, { threshold: 0.12, rootMargin: '0px 0px -6% 0px' });
    revealTargets.forEach(function (el) {
      if (el.classList.contains('rv')) return;
      el.classList.add('rv');
      var place = Array.prototype.indexOf.call(el.parentNode.children, el);
      el.style.setProperty('--rv-d', Math.min(place, 6) * 70 + 'ms');
      rvObs.observe(el);
    });
  }

  // ---------------------------------------------------------------------------------------------------------------
  // Dust in the light of the lamp: slow motes on a canvas. focus(w, h) returns the middle and radius of the light.
  function dust(canvas, focus) {
    if (!canvas || reduced) return;
    var ctx = canvas.getContext('2d'), motes = [], W = 0, H = 0, on = false, raf = 0;
    var dpr = Math.min(window.devicePixelRatio || 1, 2);
    function restart() { cancelAnimationFrame(raf); if (on && !paused) frame(); }
    onMotion.push(restart);
    function size() {
      var r = canvas.getBoundingClientRect(); W = r.width; H = r.height;
      canvas.width = Math.max(1, W * dpr); canvas.height = Math.max(1, H * dpr);
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      ctx.fillStyle = getComputedStyle(canvas).color;   // the lamp colour of the palette
    }
    function spawn(m) {
      var f = focus(W, H), a = Math.random() * Math.PI * 2, d = Math.sqrt(Math.random()) * f.r;
      m.x = f.x + Math.cos(a) * d; m.y = f.y + Math.sin(a) * d * 0.8;
      m.vx = (Math.random() - 0.5) * 0.12; m.vy = -0.04 - Math.random() * 0.12;
      m.s = 0.6 + Math.random() * 1.7; m.t = Math.random() * 6.3; m.life = 0; m.max = 500 + Math.random() * 700;
      return m;
    }
    function frame() {
      if (!on) return;
      ctx.clearRect(0, 0, W, H);
      var f = focus(W, H);
      for (var i = 0; i < motes.length; i++) {
        var m = motes[i]; m.x += m.vx; m.y += m.vy; m.t += 0.02; m.life++;
        var dx = (m.x - f.x) / f.r, dy = (m.y - f.y) / f.r, fall = Math.max(0, 1 - Math.sqrt(dx * dx + dy * dy));
        if (m.life > m.max || fall <= 0) { spawn(m); continue; }
        var fade = Math.min(1, m.life / 80) * Math.min(1, (m.max - m.life) / 80);
        ctx.globalAlpha = fall * fade * (0.4 + 0.3 * Math.sin(m.t * 2.3));
        ctx.beginPath(); ctx.arc(m.x, m.y, m.s, 0, 6.3); ctx.fill();
      }
      raf = requestAnimationFrame(frame);
    }
    size(); window.addEventListener('resize', size);
    for (var i = 0; i < 80; i++) { var m = spawn({}); m.life = Math.random() * m.max; motes.push(m); }
    new IntersectionObserver(function (es) {
      on = es[0].isIntersecting; restart();
    }).observe(canvas);
  }

  // ---------------------------------------------------------------------------------------------------------------
  // The hero: the request is typed on its card, the question is answered, then the email writes itself onto the sheet
  // of the picture and its gaps and the doubtful sentence are marked. The email is written again every few seconds.
  var hero = document.querySelector('.lp-hero');
  var scene = hero && hero.querySelector('.lp-scene');
  if (scene) {
    var plate = scene.querySelector('.lp-scene-plate');
    dust(scene.querySelector('.lp-dust'), function () {
      // the lamp of the picture, from where the plate lies in the scene
      var s = scene.getBoundingClientRect(), r = plate.getBoundingClientRect();
      return { x: r.left - s.left + r.width * 0.707, y: r.top - s.top + r.height * 0.42, r: r.height * 0.5 };
    });
  }
  if (scene && !reduced) {
    var letter = scene.querySelector('.lp-letter');
    var lines = letter ? all(letter, '.row') : [];
    var typedEl = scene.querySelector('[data-typed]');
    var floats = scene.querySelector('.lp-floats');
    var cards = !!floats && getComputedStyle(floats).display !== 'none';
    var request = typedEl ? typedEl.textContent : '';
    scene.classList.add('is-live');
    (async function () {
      if (cards && typedEl) {
        typedEl.textContent = '';
        scene.classList.add('is-typing');
        await wait(1600);
        for (var i = 0; i < request.length; i++) { typedEl.textContent = request.slice(0, i + 1); await wait(request[i] === '.' ? 220 : 20); }
        scene.classList.remove('is-typing');
        await wait(450); scene.classList.add('is-asked');
        await wait(1500); scene.classList.add('is-picked');
        await wait(600);
      } else {
        scene.classList.add('is-asked', 'is-picked');
        await wait(1500);
      }
      for (;;) {
        if (letter) letter.classList.remove('is-out');
        lines.forEach(function (l) { l.classList.remove('w', 'c'); });
        await wait(400);
        for (var w = 0; w < lines.length; w++) { lines[w].classList.add('w'); await wait(lines[w].textContent.length > 45 ? 1300 : 800); }
        await wait(700);
        for (var c = 0; c < lines.length; c++) { lines[c].classList.add('c'); await wait(260); }
        await wait(11000);
        if (letter) letter.classList.add('is-out');
        await wait(1500);
      }
    })();

    // Depth: picture, light and cards follow the pointer by different amounts.
    var tx = 0, ty = 0, cx = 0, cy = 0, moving = 0;
    function follow() {
      cx += (tx - cx) * 0.07; cy += (ty - cy) * 0.07;
      scene.style.setProperty('--mx', cx.toFixed(4));
      scene.style.setProperty('--my', cy.toFixed(4));
      moving = (Math.abs(tx - cx) > 0.001 || Math.abs(ty - cy) > 0.001) ? requestAnimationFrame(follow) : 0;
    }
    hero.addEventListener('pointermove', function (e) {
      if (e.pointerType === 'touch' || paused) return;
      var r = hero.getBoundingClientRect();
      tx = (e.clientX - r.left) / r.width - 0.5; ty = (e.clientY - r.top) / r.height - 0.5;
      if (!moving) moving = requestAnimationFrame(follow);
    });
    hero.addEventListener('pointerleave', function () { tx = 0; ty = 0; if (!moving) moving = requestAnimationFrame(follow); });
  }

  // ---------------------------------------------------------------------------------------------------------------
  // The top bar carries the night palette while it lies over a night scene (hero, film, the dark band, closing) and the
  // palette of the page everywhere else. The markup starts it in the night palette, as the page starts with the hero.
  var nav = document.querySelector('.lp-nav');
  var closing = document.querySelector('.lp-close');
  var nights = all(document, '.lp-hero, .lp-film.lp-night, .lp-band--dark');
  if (nav && hero) {
    var toneQueued = false;
    var tone = function () {
      toneQueued = false;
      var h = nav.offsetHeight;
      var night = nights.some(function (s) { var r = s.getBoundingClientRect(); return (s === hero || r.top < h * 0.5) && r.bottom > h * 0.5; })
        || (!!closing && closing.getBoundingClientRect().top < h * 0.5);
      nav.classList.toggle('lp-night', night);
    };
    window.addEventListener('scroll', function () { if (!toneQueued) { toneQueued = true; requestAnimationFrame(tone); } }, { passive: true });
    window.addEventListener('resize', tone);
    tone();
  }

  // ---------------------------------------------------------------------------------------------------------------
  // Picture bands: the picture moves a little slower than the page.
  var bands = all(document, '.lp-band');
  if (bands.length && !reduced) {
    var parQueued = false;
    var par = function () {
      parQueued = false;
      bands.forEach(function (b) {
        var r = b.getBoundingClientRect();
        if (r.bottom < -100 || r.top > window.innerHeight + 100) return;
        var p = (r.top + r.height / 2 - window.innerHeight / 2) / window.innerHeight;
        b.style.setProperty('--par', (p * -70).toFixed(1) + 'px');
      });
    };
    window.addEventListener('scroll', function () { if (!parQueued) { parQueued = true; requestAnimationFrame(par); } }, { passive: true });
    par();
  }

  // ---------------------------------------------------------------------------------------------------------------
  // The steps. On a wide screen the block is pinned and the scroll plays it: the steps change on the left, and the
  // bench on the right shows the example at that step. On other screens the steps are marked once, one after the
  // other, when they come into view, and the bench above them plays the example by itself while it can be seen. With
  // less motion asked for, all steps are marked at once and there is no bench.
  var flow = document.querySelector('.lp-flow');
  if (flow) {
    var steps = all(flow, '.lp-flow-step');
    var names = steps.map(function (s) { return s.getAttribute('data-step'); });
    var pinWhen = window.matchMedia('(min-width: 1081px) and (min-height: 620px)');
    var pinned = false, played = false;

    var setStep = function (p) {
      steps.forEach(function (st, i) {
        st.classList.toggle('has-passed', p > i);
        st.classList.toggle('is-active', p === i);
      });
    };

    var runSequence = async function () {
      await wait(240);
      if (pinned) return;
      flow.classList.add('run');
      for (var i = 0; i < steps.length; i++) {
        if (pinned) return;
        setStep(i);
        var isCheck = names[i] === 'check';
        if (isCheck) flow.classList.add('retrying');
        await wait(isCheck ? 1800 : 800);
        if (isCheck) flow.classList.remove('retrying');
      }
      if (!pinned) setStep(steps.length);
    };

    // The pinned scene.
    var stick = flow.querySelector('.lp-flow-stick');
    var live = flow.querySelector('.lp-live');
    var canPin = !!stick && !!live;
    var rows = canPin ? all(live, '.live-sheet .row') : [];
    var benchTyped = canPin ? live.querySelector('[data-typed]') : null;
    var benchRequest = benchTyped ? benchTyped.textContent : '';
    var pill = flow.querySelector('.lp-flow-pill');
    var pips = all(flow, '.lp-flow-rail i');
    var railPhase = { ask: 'ask', questions: 'ask', write: 'write', check: 'check', polish: 'check', result: 'read' };
    var phases = ['ask', 'write', 'check', 'read'];
    var has = function (n) { return names.indexOf(n) >= 0; };

    // The list and the rail at the point p (0 … number of steps).
    var renderSteps = function (p) {
      var n = steps.length, idx = Math.min(n - 1, Math.floor(p));
      var done = p >= n - 0.01;   // the last hundredth: every step is marked, as after the one pass of narrow screens
      steps.forEach(function (st, i) {
        st.classList.toggle('is-shown', i === idx);
        st.classList.toggle('is-above', i < idx);
        st.classList.toggle('has-passed', done || i < idx);
        st.classList.toggle('is-active', !done && i === idx);
      });
      pips.forEach(function (pip, i) { pip.classList.toggle('on', i === idx); pip.classList.toggle('done', i < idx); });
      flow.style.setProperty('--p', (clamp(p, 0, n - 0.0001) / n).toFixed(4));
    };

    // The bench at the point p. It knows nothing of the scroll, so the pinned scene and the self-playing one share it.
    var render = function (p) {
      var n = steps.length, idx = Math.min(n - 1, Math.floor(p)), t = clamp(p - idx, 0, 1), name = names[idx];
      var at = function (step) { var i = names.indexOf(step); return i < 0 ? 1 : (idx > i ? 1 : (idx === i ? t : 0)); };
      var a = at('ask'), q = at('questions'), w = at('write'), c = at('check'), po = at('polish'), re = at('result');
      var chars = Math.round(benchRequest.length * clamp(a * 1.35, 0, 1));
      if (benchTyped && benchTyped.textContent.length !== chars) benchTyped.textContent = benchRequest.slice(0, chars);
      live.classList.toggle('pre-q', has('questions') && !(q > 0.08));
      live.classList.toggle('pre-pick', has('questions') && !(q > 0.5));
      live.classList.toggle('pre-sheet', idx < names.indexOf('write'));
      var wn = Math.floor(clamp(w * 1.25, 0, 1) * rows.length + 0.001), cn = Math.floor(clamp(c * 1.2, 0, 1) * rows.length + 0.001);
      rows.forEach(function (r, i) { r.classList.toggle('w', i < wn); r.classList.toggle('c', i < cn); });
      live.classList.toggle('scanning', name === 'check' && t < 0.84);
      live.style.setProperty('--scan', clamp(c * 1.2, 0, 1).toFixed(3));
      if (pill) pill.classList.toggle('on', name === 'check' && t > 0.45);
      live.classList.toggle('pre-polish', has('polish') && !(po > 0.05));
      live.classList.toggle('sweep', name === 'polish' && t > 0.05 && t < 0.9);
      live.classList.toggle('pre-seal', !(re > 0.18));
      live.classList.toggle('pre-dl', !(re > 0.45));
      var ph = railPhase[name] || 'ask';
      if (live.getAttribute('data-phase') !== ph) {
        live.setAttribute('data-phase', ph);
        all(live, '.live-rail li').forEach(function (li) {
          var i = phases.indexOf(li.getAttribute('data-p'));
          li.classList.toggle('on', i === phases.indexOf(ph)); li.classList.toggle('done', i < phases.indexOf(ph));
        });
      }
    };

    var pinQueued = false;
    var onPinScroll = function () {
      pinQueued = false;
      if (!pinned) return;
      var r = flow.getBoundingClientRect(), top = parseFloat(getComputedStyle(stick).top) || 0;
      var total = r.height - stick.offsetHeight;
      var p = total > 0 ? clamp((top - r.top) / total, 0, 1) * steps.length : 0;
      renderSteps(p);
      render(p);
    };
    var queuePin = function () { if (pinned && !pinQueued) { pinQueued = true; requestAnimationFrame(onPinScroll); } };

    // Not pinned: the example plays on the bench, step by step, rests at its end and starts again. Only while in view.
    var pace = { ask: 3000, questions: 2800, write: 3600, check: 4200, polish: 2400, result: 2400 }, rest = 6000;
    var lengths = names.map(function (n) { return pace[n] || 2600; });
    var whole = lengths.reduce(function (a, b) { return a + b; }, 0);
    var clock = 0, last = 0, seen = false, frameId = 0;
    var tick = function (now) {
      frameId = 0;
      if (!seen || pinned || paused) { last = 0; return; }
      if (last) clock += Math.min(now - last, 100);
      last = now;
      if (clock > whole + rest) clock = 0;
      var left = clock, i = 0;
      while (i < lengths.length && left >= lengths[i]) { left -= lengths[i]; i++; }
      render(i < lengths.length ? i + left / lengths[i] : lengths.length);
      frameId = requestAnimationFrame(tick);
    };
    var resume = function () { if (seen && !pinned && !paused && !frameId) frameId = requestAnimationFrame(tick); };
    onMotion.push(function () { if (canPin) resume(); });
    var play = function () {
      flow.classList.add('is-played');
      live.classList.add('is-scrub');
      render(0);
      clock = 0;
      resume();
    };

    var pin = function () {
      pinned = true;
      flow.classList.remove('is-played');
      flow.classList.remove('retrying');
      flow.classList.add('is-pinned', 'run');
      live.classList.add('is-scrub');
      onPinScroll();
    };
    var unpin = function () {
      pinned = false;
      flow.classList.remove('is-pinned');
      steps.forEach(function (st) { st.classList.remove('is-shown', 'is-above'); });
      flow.classList.add('run');
      setStep(steps.length);
      played = true;
      play();
    };

    if (reduced) {
      flow.classList.add('run');
      setStep(steps.length);
    } else {
      window.addEventListener('scroll', queuePin, { passive: true });
      window.addEventListener('resize', queuePin);
      var flowObs = new IntersectionObserver(function (entries) {
        entries.forEach(function (e) {
          if (e.isIntersecting && !played && !pinned) { played = true; runSequence(); }
        });
      }, { threshold: 0.15 });
      flowObs.observe(flow);
      if (canPin && pinWhen.matches) pin(); else if (canPin) play();
      if (canPin) {
        new IntersectionObserver(function (es) {
          seen = es[0].isIntersecting;
          resume();
        }, { threshold: 0.2 }).observe(flow.querySelector('.lp-bench'));
        pinWhen.addEventListener('change', function () {
          if (pinWhen.matches && !pinned) pin(); else if (!pinWhen.matches && pinned) unpin();
        });
      }
    }
  }

  // ---------------------------------------------------------------------------------------------------------------
  // The closing: the light comes on, the letter is folded, goes into its envelope and is sealed; then the headline is
  // written. The markup stands in that end state. Here the classes are taken away and set again, once, in view.
  if (closing) {
    dust(closing.querySelector('.lp-dust'), function (W, H) { return { x: W * 0.5, y: H * 0.36, r: Math.max(W, H) * 0.42 }; });
    var env = closing.querySelector('.lp-env');
    var h2 = closing.querySelector('h2');
    if (env && h2 && !reduced) {
      var text = h2.textContent;
      h2.setAttribute('aria-label', text);
      h2.textContent = '';
      var n = 0;
      text.split(' ').forEach(function (word, wi) {
        if (wi) h2.appendChild(document.createTextNode(' '));
        var w = document.createElement('span'); w.className = 'fw'; w.setAttribute('aria-hidden', 'true');
        word.split('').forEach(function (ch) {
          var c = document.createElement('span'); c.className = 'fc'; c.textContent = ch; c.style.setProperty('--i', n++);
          w.appendChild(c);
        });
        h2.appendChild(w);
      });
      env.classList.remove('s1', 's2', 's3', 's4', 's5');
      closing.classList.remove('is-done', 'is-static');
      closing.classList.add('is-armed');
      // Plays once and is never held back by "Pause motion", because the way to start is part of it.
      var finish = function () {
        env.classList.add('s1', 's2', 's3', 's4', 's5');
        closing.classList.remove('is-armed');
        closing.classList.add('is-done', 'is-static');
      };
      var seal = async function () {
        if (paused) { finish(); return; }
        closing.classList.add('is-lit'); await pause(700);
        env.classList.add('s1'); await pause(1250);   // fold
        env.classList.add('s2'); await pause(520);    // lift above the envelope
        env.classList.add('s3'); await pause(760);    // slide into it
        env.classList.add('s4'); await pause(680);    // flap
        env.classList.add('s5'); await pause(420);    // seal
        closing.classList.add('is-done');
      };
      // The envelope is watched, not the section: on a low screen the section never shows a large enough share of itself.
      // Whoever jumps to the end of the page and sees the buttons without the envelope gets the end state at once.
      var stage = closing.querySelector('.lp-env-stage'), actions = closing.querySelector('.actions');
      var sealObs = new IntersectionObserver(function (es) {
        var inView = es.filter(function (e) { return e.isIntersecting; }).map(function (e) { return e.target; });
        if (!inView.length) return;
        sealObs.disconnect();
        if (inView.indexOf(stage) >= 0) seal(); else finish();
      }, { threshold: 0.6 });
      sealObs.observe(stage);
      if (actions) sealObs.observe(actions);
      // Nobody waits with the keyboard on a button that is not there yet.
      closing.addEventListener('focusin', function () { sealObs.disconnect(); if (!closing.classList.contains('is-static')) finish(); });
    }
  }
})();
