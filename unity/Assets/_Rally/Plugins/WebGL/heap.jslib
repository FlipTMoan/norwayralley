/*
 * The wasm memory on iPhone and iPad (Core/WebHeap.cs). WebKit grows a wasm memory in place only where it could reserve 4 GB of addresses;
 * elsewhere it makes a new block, copies everything and frees the old one (WasmMemory.cpp, MemoryMode::BoundsChecking): each growth step
 * needs old + new at once and stops the page while it copies. Our memory grows in some 25 steps, so the start's peak was about twice the heap.
 */
mergeInto(LibraryManager.library, {
  /** Grow the memory once to `mb` (untouched pages take no real memory). 0: not iOS, 1: done or already that big, −1: refused. */
  RallyHeapReserve__deps: ['$growMemory'],
  RallyHeapReserve: function (mb, anywhere) {
    var p = navigator.platform || '';
    if (!anywhere && !/iPhone|iPad|iPod/.test(p) && !(p === 'MacIntel' && navigator.maxTouchPoints > 1)) return 0;
    if (HEAPU8.length >= mb * 1048576) return 1;
    return growMemory(mb * 1048576) ? 1 : -1;
  },

  /** The used part of the memory in MB for the start diagnostics (index.html): its size says nothing once it is reserved. */
  RallyHeapUsed: function (mb) { window.rallyHeapUsed = mb; },
});
