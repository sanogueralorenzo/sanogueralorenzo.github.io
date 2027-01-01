use axum::{
    body::Bytes,
    http::{HeaderMap, HeaderValue, StatusCode, header},
    response::{IntoResponse, Response},
};
use sha2::{Digest, Sha256};
use std::sync::LazyLock;

struct Asset {
    path: &'static str,
    mime: &'static str,
    bytes: &'static [u8],
    brotli: Option<&'static [u8]>,
}

macro_rules! file {
    ($path:literal, $name:literal, $mime:literal) => {
        Asset {
            path: $path,
            mime: $mime,
            bytes: include_bytes!(concat!("../../client/", $name)),
            brotli: None,
        }
    };
    ($path:literal, $mime:literal) => {
        Asset {
            path: $path,
            mime: $mime,
            bytes: include_bytes!(concat!("../../client/dist", $path)),
            brotli: Some(include_bytes!(concat!("../../client/dist", $path, ".br"))),
        }
    };
}

const FILES: &[Asset] = &[
    file!("/", "index.html", "text/html; charset=utf-8"),
    file!("/app.js", "text/javascript"),
    file!("/highlight.js", "text/javascript"),
    file!("/app.css", "text/css"),
    file!("/sw.js", "sw.js", "text/javascript"),
    file!(
        "/manifest.webmanifest",
        "manifest.webmanifest",
        "application/manifest+json"
    ),
    file!("/icon.svg", "icon.svg", "image/svg+xml"),
    file!("/codex.png", "codex.png", "image/png"),
    file!("/claude.png", "claude.png", "image/png"),
    file!("/180.png", "180.png", "image/png"),
    file!("/192.png", "192.png", "image/png"),
    file!("/512.png", "512.png", "image/png"),
];

pub(super) static VERSION: LazyLock<String> = LazyLock::new(|| {
    let mut hash = Sha256::new();
    for asset in FILES {
        hash.update(asset.path);
        hash.update(asset.bytes);
    }
    format!("{:x}", hash.finalize())
});

static ETAG: LazyLock<HeaderValue> =
    LazyLock::new(|| format!("W/\"{}\"", *VERSION).parse().unwrap());

pub(super) fn serve(path: &str, request: &HeaderMap) -> Response {
    let Some(asset) = FILES.iter().find(|asset| asset.path == path) else {
        return StatusCode::NOT_FOUND.into_response();
    };
    let brotli = asset.brotli.filter(|_| {
        request
            .get(header::ACCEPT_ENCODING)
            .and_then(|value| value.to_str().ok())
            .is_some_and(|list| {
                list.split(',')
                    .any(|enc| enc.trim().eq_ignore_ascii_case("br"))
            })
    });
    let mut response = if request.get(header::IF_NONE_MATCH) == Some(&*ETAG) {
        StatusCode::NOT_MODIFIED.into_response()
    } else if let Some(bytes) = brotli {
        (
            [(header::CONTENT_ENCODING, "br")],
            Bytes::from_static(bytes),
        )
            .into_response()
    } else if matches!(path, "/" | "/sw.js") {
        str::from_utf8(asset.bytes)
            .unwrap()
            .replace("__AGENT_UI__", &VERSION)
            .into_response()
    } else {
        Bytes::from_static(asset.bytes).into_response()
    };
    let headers = response.headers_mut();
    headers.insert(header::ETAG, ETAG.clone());
    headers.insert(header::CACHE_CONTROL, HeaderValue::from_static("no-cache"));
    headers.insert(header::CONTENT_TYPE, HeaderValue::from_static(asset.mime));
    if asset.brotli.is_some() {
        headers.insert(header::VARY, HeaderValue::from_static("Accept-Encoding"));
    }
    headers.insert(header::CONTENT_SECURITY_POLICY, HeaderValue::from_static("default-src 'self'; img-src 'self' blob: data: https:; media-src 'self' blob: https:; object-src 'none'; frame-ancestors 'none'; base-uri 'none'"));
    response
}
