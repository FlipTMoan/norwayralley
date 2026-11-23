/*
 * The road-webcam glimpse after a speed-camera flash (Rally.Geo.WebcamDom): a small panel in the lower right corner over
 * the canvas with a Statens vegvesen webcam still as an <img> (kamera.atlas.vegvesen.no sends no CORS header, so WebGL
 * cannot read it as a texture; an <img> needs none) and a caption. Non-blocking (pointer-events none); it hides itself
 * after `ms`, and at once when the image fails to load (offline, camera down).
 */
mergeInto(LibraryManager.library, {
  RallyWebcamShow: function (urlPtr, captionPtr, ms) {
    var url = UTF8ToString(urlPtr), caption = UTF8ToString(captionPtr);
    var box = document.getElementById('rally-webcam');
    if (!box) {
      box = document.createElement('div');
      box.id = 'rally-webcam';
      box.style.cssText = 'position:fixed;right:16px;bottom:64px;width:min(320px,42vw);z-index:20;pointer-events:none;' +
        'background:rgba(0,0,0,.72);border:1px solid rgba(255,196,64,.6);border-radius:6px;padding:4px;display:none;' +
        'font:11px/1.3 system-ui,sans-serif;color:#fff;';
      var img = document.createElement('img');
      img.style.cssText = 'display:block;width:100%;height:auto;border-radius:3px;';
      img.alt = 'Road webcam';
      var cap = document.createElement('div');
      cap.style.cssText = 'margin-top:3px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;';
      box.appendChild(img); box.appendChild(cap);
      document.body.appendChild(box);
      img.onerror = function () { box.style.display = 'none'; };
      img.onload = function () { if (box.dataset.want === '1') box.style.display = 'block'; };
    }
    var im = box.firstChild, cp = box.lastChild;
    clearTimeout(box._rallyTimer);
    box.dataset.want = '1';
    box.style.display = 'none';            // shown once the image has loaded
    cp.textContent = caption;
    im.src = url + (url.indexOf('?') < 0 ? '?' : '&') + 't=' + Date.now();   // a fresh still, not the browser's cached one
    box._rallyTimer = setTimeout(function () { box.dataset.want = '0'; box.style.display = 'none'; }, ms);
  },

  RallyWebcamHide: function () {
    var box = document.getElementById('rally-webcam');
    if (box) { clearTimeout(box._rallyTimer); box.dataset.want = '0'; box.style.display = 'none'; }
  },
});
