use axum::http::StatusCode;
use base64::{Engine, engine::general_purpose::URL_SAFE_NO_PAD};
use regex::Regex;
use serde::{Deserialize, Serialize};
use serde_json::{Value, json};
use std::{
    fs,
    io::Write,
    os::unix::fs::PermissionsExt,
    path::{Path, PathBuf},
    sync::{Arc, LazyLock, Mutex},
    time::{Duration, Instant, SystemTime, UNIX_EPOCH},
};
use subtle::ConstantTimeEq;
use tokio::sync::watch;

#[derive(Clone, Copy, Eq, PartialEq)]
pub(crate) enum Browser {
    Chromium,
    WebKit,
}

impl Browser {
    pub(crate) fn from_origin(origin: &str) -> Option<Self> {
        static CHROMIUM: LazyLock<Regex> =
            LazyLock::new(|| Regex::new(r"\Achrome-extension://[a-p]{32}\z").unwrap());
        static WEBKIT: LazyLock<Regex> = LazyLock::new(|| {
            Regex::new(
                r"\A(?:safari-web-extension|webkit-extension)://[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}\z",
            )
            .unwrap()
        });
        if CHROMIUM.is_match(origin) {
            Some(Self::Chromium)
        } else if WEBKIT.is_match(origin) {
            Some(Self::WebKit)
        } else {
            None
        }
    }

    fn paths(self) -> (&'static str, &'static str) {
        match self {
            Self::Chromium => ("pairing.json", "extension/bridge-pairing.json"),
            Self::WebKit => (
                "webkit-pairing.json",
                "extension/webkit-bridge-pairing.json",
            ),
        }
    }
}

#[derive(Deserialize, Serialize)]
struct Credentials {
    origin: String,
    token: String,
}

struct State {
    saved: Option<Credentials>,
    code: Option<String>,
    deadline: Instant,
}

pub(crate) struct Pairing {
    credentials: PathBuf,
    bootstrap: PathBuf,
    state: Mutex<State>,
    rotated: watch::Sender<u64>,
}

fn random(bytes: usize) -> Result<String, String> {
    let mut raw = vec![0; bytes];
    getrandom::fill(&mut raw).map_err(|_| "System randomness unavailable")?;
    Ok(URL_SAFE_NO_PAD.encode(raw))
}

pub(crate) fn equal(a: &str, b: &str) -> bool {
    bool::from(a.as_bytes().ct_eq(b.as_bytes()))
}

pub(crate) fn private_dir(path: &Path) -> Result<(), String> {
    fs::create_dir_all(path).map_err(|_| "Cannot create private directory")?;
    fs::set_permissions(path, fs::Permissions::from_mode(0o700))
        .map_err(|_| "Cannot secure private directory".into())
}

pub(crate) fn private_json(path: &Path, value: &Value) -> Result<(), String> {
    let parent = path.parent().unwrap();
    private_dir(parent)?;
    let mut file =
        tempfile::NamedTempFile::new_in(parent).map_err(|_| "Cannot create private file")?;
    file.write_all(value.to_string().as_bytes())
        .map_err(|_| "Cannot write private file")?;
    file.as_file()
        .sync_all()
        .map_err(|_| "Cannot save private file")?;
    file.persist(path)
        .map_err(|_| "Cannot replace private file")?;
    fs::set_permissions(path, fs::Permissions::from_mode(0o600))
        .map_err(|_| "Cannot secure private file".into())
}

impl Pairing {
    pub(crate) fn start(
        home: &Path,
        browser: Browser,
        ttl: Duration,
        mut shutdown: watch::Receiver<bool>,
    ) -> Result<Arc<Self>, String> {
        let (credentials, bootstrap) = browser.paths();
        let credentials = home.join(credentials);
        let bootstrap = home.join(bootstrap);
        let saved = if credentials.exists() {
            let saved: Credentials = serde_json::from_slice(
                &fs::read(&credentials).map_err(|_| "Cannot read saved pairing")?,
            )
            .map_err(|_| "Invalid saved pairing")?;
            if Browser::from_origin(&saved.origin) != Some(browser) || saved.token.is_empty() {
                return Err("Invalid saved pairing".into());
            }
            fs::set_permissions(&credentials, fs::Permissions::from_mode(0o600))
                .map_err(|_| "Cannot secure saved pairing")?;
            Some(saved)
        } else {
            None
        };
        let code = random(24)?;
        let expires = SystemTime::now()
            .duration_since(UNIX_EPOCH)
            .map_err(|_| "Invalid clock")?
            .as_millis()
            + ttl.as_millis();
        private_json(&bootstrap, &json!({ "code": code, "expiresAt": expires }))?;
        let (rotated, _) = watch::channel(0);
        let pairing = Arc::new(Self {
            credentials,
            bootstrap,
            state: Mutex::new(State {
                saved,
                code: Some(code),
                deadline: Instant::now() + ttl,
            }),
            rotated,
        });
        let expire = pairing.clone();
        let mut changed = pairing.rotated.subscribe();
        tokio::spawn(async move {
            tokio::select! {
                _ = tokio::time::sleep(ttl) => expire.clear(),
                _ = changed.changed() => {},
                _ = shutdown.changed() => {},
            }
        });
        Ok(pairing)
    }

    pub(crate) fn clear(&self) {
        self.clear_locked(&mut self.state.lock().unwrap());
    }

    fn clear_locked(&self, state: &mut State) {
        let _ = fs::remove_file(&self.bootstrap);
        state.code = None;
    }

    pub(crate) fn is_paired(&self) -> bool {
        self.state.lock().unwrap().saved.is_some()
    }

    pub(crate) fn authenticated(&self, origin: &str, authorization: &str) -> bool {
        self.state
            .lock()
            .unwrap()
            .saved
            .as_ref()
            .is_some_and(|saved| {
                saved.origin.eq_ignore_ascii_case(origin)
                    && equal(authorization, &format!("Bearer {}", saved.token))
            })
    }

    pub(crate) fn stream(&self, origin: &str) -> Option<(String, watch::Receiver<u64>)> {
        let state = self.state.lock().unwrap();
        let saved = state
            .saved
            .as_ref()
            .filter(|saved| saved.origin.eq_ignore_ascii_case(origin))?;
        Some((saved.token.clone(), self.rotated.subscribe()))
    }

    pub(crate) fn redeem(
        &self,
        origin: String,
        body: &Value,
    ) -> Result<Value, (StatusCode, &'static str)> {
        let mut state = self.state.lock().unwrap();
        let code = body["code"].as_str().unwrap_or("");
        if !state
            .code
            .as_ref()
            .is_some_and(|expected| Instant::now() <= state.deadline && equal(code, expected))
        {
            return Err((
                StatusCode::FORBIDDEN,
                "Automatic pairing expired. Run agent-bridge stop, then agent-bridge start, then reload Agent Bridge.",
            ));
        }
        let saved = Credentials {
            origin,
            token: random(32).map_err(|_| (StatusCode::INTERNAL_SERVER_ERROR, "Pairing failed"))?,
        };
        let value = serde_json::to_value(&saved).unwrap();
        private_json(&self.credentials, &value)
            .map_err(|_| (StatusCode::INTERNAL_SERVER_ERROR, "Cannot save pairing"))?;
        state.saved = Some(saved);
        self.clear_locked(&mut state);
        self.rotated.send_modify(|version| *version += 1);
        Ok(value)
    }
}
