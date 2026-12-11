// Before the program starts in the browser (emcc --pre-js).
// The page's query string becomes the environment, so the runtime's switches work as on the PC
// (index.html?MGRT_PROFILE=1&MGRT_NOAUDIO=1).
// For the tests (tests/web_run.py): with MGRT_UPLOAD=<url> what the program printed and the
// screenshot (MGRT_SCREENSHOT, with MGRT_FRAMES) are posted there when it ends.
var mgrtOutput = [];
(function () {
    var shown = Module.print, shownErr = Module.printErr;
    Module.print = function (text) { mgrtOutput.push(text); if (shown) shown(text); else console.log(text); };
    Module.printErr = function (text) { mgrtOutput.push(text); if (shownErr) shownErr(text); else console.error(text); };
})();
function mgrtUpload(last) {
    var url = ENV.MGRT_UPLOAD, shot = null;
    if (!url) return;
    if (last) mgrtOutput.push(last);
    try { shot = FS.readFile(ENV.MGRT_SCREENSHOT); } catch (e) { }
    fetch(url + '/output', { method: 'POST', body: mgrtOutput.join('\n') + '\n' })
        .then(function () { return shot ? fetch(url + '/screenshot', { method: 'POST', body: shot }) : null; })
        .then(function () { return fetch(url + '/done', { method: 'POST' }); });
}
Module.preRun = Module.preRun || [];
Module.preRun.push(function () {
    new URLSearchParams(location.search).forEach(function (value, name) { ENV[name] = value; });
});
Module.onExit = function () { mgrtUpload(null); };
Module.onAbort = function (what) { mgrtUpload('mgrt: aborted: ' + what); };
window.addEventListener('error', function (e) { mgrtUpload('mgrt: script error: ' + e.message); });
window.addEventListener('unhandledrejection', function (e) { mgrtUpload('mgrt: script error: ' + e.reason); });
