(() => {
    "use strict";

    function getVideoSource(value, pageUrl) {
        if (typeof value !== "string" || !value.trim()) return null;
        let url;
        try {
            url = new URL(value, pageUrl);
        } catch {
            return null;
        }
        if (url.protocol !== "https:" && !(url.protocol === "http:" && url.origin === new URL(pageUrl).origin)) return null;

        let youtubeId;
        if (url.hostname === "youtu.be") {
            youtubeId = url.pathname.split("/")[1];
        } else if (["youtube.com", "www.youtube.com", "m.youtube.com"].includes(url.hostname)) {
            const [, route, id] = url.pathname.split("/");
            youtubeId = ["shorts", "embed", "live"].includes(route) ? id : url.searchParams.get("v");
        }
        if (/^[A-Za-z0-9_-]{11}$/.test(youtubeId || "")) {
            return { kind: "youtube", id: youtubeId, url: "https://www.youtube.com/watch?v=" + youtubeId };
        }
        if (/\.(mp4|webm)$/i.test(url.pathname)) return { kind: "file", url: url.href };
        return null;
    }

    const config = window.repoModSyncVideo || {};
    const source = getVideoSource(config.url, document.baseURI);
    if (!source) return;

    const stage = document.getElementById("video-stage");
    const play = document.getElementById("video-play");
    const link = document.getElementById("video-link");
    const title = config.title || "RepoModSync プレイ動画";

    document.getElementById("video-placeholder").hidden = true;
    document.getElementById("video-caption").textContent = title;
    play.hidden = false;
    link.href = source.url;
    link.hidden = false;
    play.addEventListener("click", () => {
        let player;
        if (source.kind === "youtube") {
            player = document.createElement("iframe");
            player.src = "https://www.youtube-nocookie.com/embed/" + source.id + "?autoplay=1&rel=0";
            player.title = title;
            player.allow = "autoplay; encrypted-media; picture-in-picture; fullscreen";
            player.allowFullscreen = true;
            player.referrerPolicy = "strict-origin-when-cross-origin";
        } else {
            player = document.createElement("video");
            player.src = source.url;
            player.controls = true;
            player.autoplay = true;
            player.playsInline = true;
            player.setAttribute("aria-label", title);
        }
        player.tabIndex = 0;
        stage.replaceChildren(player);
        player.focus({ preventScroll: true });
    }, { once: true });
})();
