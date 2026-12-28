// The scripts of the website. Every page also works without them.
(() => {
  const root = document.documentElement;
  const update = () => root.classList.toggle('is-scrolled', window.scrollY > 8);
  window.addEventListener('scroll', update, { passive: true });
  update();

  const canMove = !window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  window.addEventListener('load', () => {
    const [hero, strip, zoom, gallery] = ['.hero', '.strip', '.zoom', '.gallery'].map(name => document.querySelector(name));
    if (hero && canMove) {
      moveWall(hero);
    }
    if (strip) {
      addStripButtons(strip);
    }
    if (zoom && canMove) {
      zoomWithScroll(zoom);
    }
    if (gallery) {
      addViewer(gallery);
    }
  });

  // Lunet answers "No results found" until its index is loaded. Ask again then.
  if (typeof DefaultLunetSearchPromise !== 'undefined') {
    DefaultLunetSearchPromise.then(() => {
      const search = document.getElementById('search-input');
      if (search?.value) {
        search.dispatchEvent(new Event('input'));
      }
    });
  }

  // Each column has its pictures twice, so it can start again without a jump
  function moveWall(hero) {
    const pixelsPerSecond = 16;
    hero.querySelectorAll('.wall-column').forEach((column, index) => {
      const duration = column.offsetHeight / pixelsPerSecond;
      column.style.setProperty('--duration', `${duration.toFixed(1)}s`);
      column.style.setProperty('--delay', `${(-duration * [0.02, 0.3, 0.55, 0.85, 0.4][index]).toFixed(1)}s`);
      column.append(...[...column.children].map(image => image.cloneNode()));
    });
    hero.classList.add('is-moving');

    let isPausedByReader = false;
    let isVisible = true;
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'round-button pause-button';
    const show = () => {
      hero.classList.toggle('is-paused', isPausedByReader || !isVisible);
      button.setAttribute('aria-label', isPausedByReader ? 'Move the pictures' : 'Stop the pictures');
      button.innerHTML = `<i class="bi bi-${isPausedByReader ? 'play' : 'pause'}-fill" aria-hidden="true"></i>`;
    };
    button.addEventListener('click', () => {
      isPausedByReader = !isPausedByReader;
      show();
    });
    new IntersectionObserver(([entry]) => {
      isVisible = entry.isIntersecting;
      show();
    }).observe(hero);
    hero.append(button);
    show();
  }

  function addStripButtons(strip) {
    const buttons = document.querySelector('.strip-buttons');
    const [previous, next] = buttons.children;
    const showEnds = () => {
      previous.disabled = strip.scrollLeft < 8;
      next.disabled = strip.scrollLeft > strip.scrollWidth - strip.clientWidth - 8;
    };
    for (const button of buttons.children) {
      button.addEventListener('click', () => {
        const [first, second] = strip.children;
        strip.scrollBy({ left: button.dataset.strip * (second.offsetLeft - first.offsetLeft), behavior: canMove ? 'smooth' : 'auto' });
      });
    }
    strip.addEventListener('scroll', showEnds, { passive: true });
    buttons.hidden = false;
    showEnds();
  }

  // The pictures show a page of 800 x 500 units, each one twice as near as the one before, around the same point. eng/images/web.sh draws them.
  function zoomWithScroll(zoom) {
    const width = 800;
    const point = { x: 497.52, y: 424.73 };
    const frame = zoom.querySelector('.zoom-frame');
    const value = zoom.querySelector('.zoom-value');
    const images = [...frame.querySelectorAll('img')].map(element => ({ element, scale: Number(element.dataset.zoom) }));
    const largest = images.at(-1).scale;
    zoom.classList.add('is-live');

    let isWaiting = false;
    const draw = () => {
      isWaiting = false;
      const bounds = zoom.getBoundingClientRect();
      const way = Math.min(1, Math.max(0, -bounds.top / (bounds.height - window.innerHeight)));
      const scale = largest ** Math.min(1, Math.max(0, (way - 0.06) / 0.84));
      const pixels = frame.clientWidth / width;
      for (const image of images) {
        const isNeeded = image.scale <= 2 * scale && image.scale > scale / 4;
        image.element.style.visibility = isNeeded ? 'visible' : 'hidden';
        if (isNeeded) {
          const distance = (1 / scale - 1 / image.scale) * scale * pixels;
          image.element.style.transform = `translate(${distance * point.x}px, ${distance * point.y}px) scale(${scale / image.scale})`;
        }
      }
      value.textContent = `${scale < 10 ? scale.toFixed(1) : Math.round(scale)}×`;
    };
    const request = () => {
      if (!isWaiting) {
        isWaiting = true;
        requestAnimationFrame(draw);
      }
    };
    window.addEventListener('scroll', request, { passive: true });
    window.addEventListener('resize', request);
    draw();
  }

  // Without this, a picture of the gallery is a link to its file
  function addViewer(gallery) {
    const links = [...gallery.querySelectorAll('li > a:first-child')];
    const viewer = document.createElement('dialog');
    viewer.className = 'viewer';
    viewer.innerHTML = `<img alt="">
      <button type="button" class="round-button" data-step="-1" aria-label="Previous picture"><i class="bi bi-arrow-left" aria-hidden="true"></i></button>
      <p aria-live="polite"></p>
      <button type="button" class="round-button" data-step="1" aria-label="Next picture"><i class="bi bi-arrow-right" aria-hidden="true"></i></button>
      <button type="button" class="round-button viewer-close" aria-label="Close"><i class="bi bi-x-lg" aria-hidden="true"></i></button>`;
    const [image, title] = [viewer.querySelector('img'), viewer.querySelector('p')];
    let current = 0;
    const show = index => {
      current = (index + links.length) % links.length;
      const small = links[current].querySelector('img');
      image.src = links[current].href;
      image.alt = small.alt;
      title.textContent = links[current].parentElement.querySelector('strong').textContent.replace(/\.$/, '');
    };
    links.forEach((link, index) => link.addEventListener('click', event => {
      if (event.button === 0 && !event.metaKey && !event.ctrlKey && !event.shiftKey) {
        event.preventDefault();
        show(index);
        viewer.showModal();
      }
    }));
    viewer.addEventListener('click', event => {
      const button = event.target.closest('button');
      if (button?.dataset.step) {
        show(current + Number(button.dataset.step));
      } else if (event.target !== image) {
        viewer.close();
      }
    });
    viewer.addEventListener('keydown', event => {
      const step = { ArrowLeft: -1, ArrowRight: 1 }[event.key];
      if (step) {
        event.preventDefault();
        show(current + step);
      }
    });
    viewer.addEventListener('close', () => {
      image.removeAttribute('src');
      links[current].focus();
    });
    document.body.append(viewer);
  }
})();
