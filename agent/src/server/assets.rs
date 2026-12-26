use axum::{
    body::Bytes,
    http::{StatusCode, header},
    response::{IntoResponse, Response},
};
use sha2::{Digest, Sha256};
use std::sync::LazyLock;

macro_rules! file {
    ($path:literal, $name:literal, $mime:literal) => {
        (
            $path,
            $mime,
            include_bytes!(concat!("../../web/", $name)).as_slice(),
        )
    };
}

const FILES: &[(&str, &str, &[u8])] = &[
    file!("/", "index.html", "text/html; charset=utf-8"),
    file!("/app.js", "dist/app.js", "text/javascript"),
    file!("/highlight.js", "dist/highlight.js", "text/javascript"),
    file!("/app.css", "app.css", "text/css"),
    file!("/sw.js", "sw.js", "text/javascript"),
    file!(
        "/manifest.webmanifest",
        "manifest.webmanifest",
        "application/manifest+json"
    ),
    file!("/serif.ttf", "serif.ttf", "font/ttf"),
    file!("/icon.svg", "icon.svg", "image/svg+xml"),
    file!("/codex.png", "codex.png", "image/png"),
    file!("/claude.png", "claude.png", "image/png"),
    file!("/180.png", "180.png", "image/png"),
    file!("/192.png", "192.png", "image/png"),
    file!("/512.png", "512.png", "image/png"),
];

pub(super) static VERSION: LazyLock<String> = LazyLock::new(|| {
    let mut hash = Sha256::new();
    for (path, _, bytes) in FILES {
        hash.update(path);
        hash.update(bytes);
    }
    format!("{:x}", hash.finalize())
});

pub(super) fn serve(path: &str) -> Response {
    let Some(&(_, mime, bytes)) = FILES.iter().find(|(url, _, _)| *url == path) else {
        return StatusCode::NOT_FOUND.into_response();
    };
    let body = match path {
        "/" | "/sw.js" => Bytes::from(
            str::from_utf8(bytes)
                .unwrap()
                .replace("__AGENT_UI__", &VERSION),
        ),
        _ => Bytes::from_static(bytes),
    };
    ([
        (header::CONTENT_TYPE, mime),
        (header::CACHE_CONTROL, "no-cache"),
        (header::CONTENT_SECURITY_POLICY, "default-src 'self'; img-src 'self' blob: data: https:; media-src 'self' blob:; object-src 'none'; frame-ancestors 'none'; base-uri 'none'"),
    ], body).into_response()
}
