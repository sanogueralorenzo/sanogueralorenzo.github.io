export function whenVisible(load: (node: HTMLElement) => void) {
  const observer = new IntersectionObserver(entries => {
    for (const { target, isIntersecting } of entries) {
      if (!isIntersecting && target.isConnected) continue
      observer.unobserve(target)
      if (target.isConnected && isIntersecting && target instanceof HTMLElement) load(target)
    }
  }, { rootMargin: '200px' })
  return (node: HTMLElement) => observer.observe(node)
}
