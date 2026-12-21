// Runs in a new document before the player starts. No network calls or timers.
(() => {
    'use strict';
    if (!/^https?:$/.test(location.protocol) ||
        !/^(?:(?:www|m|music|gaming)\.)?youtube(?:-nocookie)?\.com\.?$/i.test(location.hostname)) return;

    const fields = ['adPlacements', 'playerAds', 'adSlots'];
    function player(data) {
        if (!data || typeof data !== 'object' ||
            !(data.videoDetails || data.playabilityStatus || data.streamingData)) return;
        for (const key of fields) {
            if (Array.isArray(data[key]) && data[key].length) data[key] = [];
        }
    }
    function clean(data) {
        if (data && typeof data === 'object') {
            try {
                player(data);
                if (data.playerResponse) player(data.playerResponse);
            } catch (_) { /* A frozen response should still reach the page. */ }
        }
        return data;
    }

    // Initial inline response. Preserve the value and normal write semantics.
    try {
        let response = clean(window.ytInitialPlayerResponse);
        Object.defineProperty(window, 'ytInitialPlayerResponse', {
            configurable: true, enumerable: true,
            get() { return response; },
            set(next) { response = clean(next); }
        });
    } catch (_) {}

    // Subsequent videos in the same document. No response cloning, stream
    // interception, recursive JSON traversal or changes to playback settings.
    const parse = JSON.parse;
    JSON.parse = function parseJSON(text, reviver) {
        return clean(Reflect.apply(parse, this, arguments));
    };
    if (typeof Response !== 'undefined') {
        const json = Response.prototype.json;
        Response.prototype.json = function jsonBody() {
            return Reflect.apply(json, this, arguments).then(clean);
        };
    }

    function styles() {
        const sheet = document.createElement('style');
        sheet.id = 'vela-yt-style';
        sheet.textContent = `
            #masthead-ad, #player-ads, #panels > ytd-ads-engagement-panel-content-renderer,
            ytd-ad-slot-renderer, ytd-in-feed-ad-layout-renderer, ytd-display-ad-renderer,
            ytd-promoted-sparkles-web-renderer, ytd-promoted-video-renderer,
            ytd-promoted-sparkles-text-search-renderer, ytd-compact-promoted-video-renderer,
            ytd-companion-slot-renderer, ytd-action-companion-ad-renderer,
            ytd-video-masthead-ad-v3-renderer,
            ytd-rich-item-renderer:has(ytd-ad-slot-renderer),
            ytd-rich-item-renderer:has(ytd-display-ad-renderer),
            ytm-ad-slot-renderer, ytm-promoted-sparkles-web-renderer,
            ytm-promoted-sparkles-text-search-renderer, ytm-companion-ad-renderer,
            .ytp-ad-overlay-container, .ytp-ad-image-overlay
            { display:none !important; }
        `;
        (document.head || document.documentElement).appendChild(sheet);
    }
    if (document.head) styles();
    else {
        const start = new MutationObserver(() => {
            if (document.head) { start.disconnect(); styles(); }
        });
        start.observe(document, {childList:true, subtree:true});
        document.addEventListener('DOMContentLoaded', () => {
            start.disconnect();
            if (!document.getElementById('vela-yt-style')) styles();
        }, {once:true});
    }
})();
