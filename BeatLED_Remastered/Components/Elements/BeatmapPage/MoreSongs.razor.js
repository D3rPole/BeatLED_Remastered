// Infinite scrolling for the "More songs" result list.
// Calls LoadMoreFromScroll on the component whenever the sentinel at the end of the list
// comes within `preloadPx` of the visible area of the scroll container.
export function observeEndOfList(scrollRoot, sentinel, dotNet, preloadPx = 300) {
    let busy = false;
    let disposed = false;

    const sentinelNearView = () => {
        if (!sentinel.isConnected) return false;
        const rootRect = scrollRoot.getBoundingClientRect();
        const sentinelRect = sentinel.getBoundingClientRect();
        return sentinelRect.top <= rootRect.bottom + preloadPx;
    };

    const loadIfNeeded = async () => {
        if (busy || disposed || !sentinelNearView()) return;
        busy = true;
        try {
            await dotNet.invokeMethodAsync("LoadMoreFromScroll");
        } catch (error) {
            console.error("Loading more songs failed", error);
        } finally {
            busy = false;
        }
    };

    const observer = new IntersectionObserver(
        entries => { if (entries.some(e => e.isIntersecting)) loadIfNeeded(); },
        { root: scrollRoot, rootMargin: `0px 0px ${preloadPx}px 0px` });
    observer.observe(sentinel);

    return {
        // Called by the component after it rendered a new page: the observer does not fire again
        // while the sentinel stays in view, so a page that does not fill the list needs this check.
        check: () => loadIfNeeded(),
        dispose: () => {
            disposed = true;
            observer.disconnect();
        }
    };
}
