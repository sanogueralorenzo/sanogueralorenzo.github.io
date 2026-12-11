const profile = document.querySelector(".profile");
const links = profile.querySelector("nav");
const portrait = profile.querySelector("picture");
const index = document.querySelector(".index");
const items = profile.querySelectorAll("h1, nav a, picture");
const reducedMotion = matchMedia("(prefers-reduced-motion: reduce)");
const timing = { duration: 220, easing: "ease-out" };
let previous;

new ResizeObserver(() => {
  const direction = getComputedStyle(links).flexDirection;
  const positions = new Map();
  for (const item of items) {
    positions.set(item, { x: item.offsetLeft, y: item.offsetTop, height: item.offsetHeight });
  }

  if (previous && previous.direction !== direction && !reducedMotion.matches) {
    for (const [item, to] of positions) {
      const from = previous.positions.get(item);
      const x = item === portrait ? 0 : from.x - to.x;
      const move = `translate(${x}px, ${from.y - to.y}px)`;
      item.animate({ transform: [`${move} scale(${from.height / to.height})`, "none"] }, timing);
    }

    index.animate({ translate: [`0 ${previous.top - index.offsetTop}px`, "none"] }, timing);
  }

  previous = { direction, positions, top: index.offsetTop };
}).observe(profile);
