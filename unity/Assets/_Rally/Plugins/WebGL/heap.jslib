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

  /**
   * The page keeps the unpacked data file for the whole visit: one buffer of 36 MB, which every file of the game is a view into. The type table in it (global-metadata.dat, 9.6 MB) is copied into the
   * game's own memory when the engine starts and never read again: the other files get buffers of their own, and the big one goes. Answers the bytes let go of, 0: nothing.
   */
  RallyForgetTypes__deps: ['$FS'],
  RallyForgetTypes: function () {
    try {
      var node = FS.lookupPath('/Il2CppData/Metadata/global-metadata.dat').node, whole = node.contents.buffer, size = node.contents.length;
      if (whole === HEAPU8.buffer || whole.byteLength < size * 2) return 0;
      var own = function (dir) {
        for (var name in dir.contents) {
          var n = dir.contents[name];
          if (FS.isDir(n.mode)) { if (!n.mounted && n.mount === dir.mount) own(n); }
          else if (n !== node && n.contents && n.contents.buffer === whole) n.contents = n.contents.slice();
        }
      };
      own(FS.root);
      node.contents = new Uint8Array(0); node.usedBytes = 0;
      return size;
    } catch (e) { console.warn('heap: the type table stays', e); return 0; }
  },

  /** The used part of the memory in MB for the start diagnostics (index.html): its size says nothing once it is reserved. */
  RallyHeapUsed: function (mb) { window.rallyHeapUsed = mb; },
});
