use axum::http::StatusCode;
use base64::{Engine, engine::general_purpose::URL_SAFE_NO_PAD};
use regex::Regex;
use serde::{Deserialize, Serialize};
use std::{
    fs,
    os::unix::fs::PermissionsExt,
    path::{Path, PathBuf},
    sync::{Arc, LazyLock, Mutex},
    time::{Duration, Instant, SystemTime, UNIX_EPOCH},
};
use subtle::ConstantTimeEq;
use tokio::sync::watch;

pub(crate) fn valid_origin(origin: &str) -> bool {
    static ORIGIN: LazyLock<Regex> =
        LazyLock::new(|| Regex::new(r"\Achrome-extension://[a-p]{32}\z").unwrap());
    ORIGIN.is_match(origin)
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
struct Bootstrap<'a> {
    code: &'a str,
    expires_at: u128,
}

#[derive(Clone, Deserialize, Serialize)]
pub(crate) struct Credentials {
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

fn private_dir(path: &Path) -> Result<(), String> {
    fs::create_dir_all(path).map_err(|_| "Cannot create private directory")?;
    fs::set_permissions(path, fs::Permissions::from_mode(0o700))
        .map_err(|_| "Cannot secure private directory".into())
}

fn private_json(path: &Path, value: &impl Serialize) -> Result<(), String> {
    let parent = path.parent().unwrap();
    private_dir(parent)?;
    let mut file =
        tempfile::NamedTempFile::new_in(parent).map_err(|_| "Cannot create private file")?;
    serde_json::to_writer(&mut file, value).map_err(|_| "Cannot write private file")?;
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
        ttl: Duration,
        mut shutdown: watch::Receiver<bool>,
    ) -> Result<Arc<Self>, String> {
        let credentials = home.join("pairing.json");
        let bootstrap = home.join("extension/bridge-pairing.json");
        let saved = if credentials.exists() {
            let saved: Credentials = serde_json::from_slice(
                &fs::read(&credentials).map_err(|_| "Cannot read saved pairing")?,
            )
            .map_err(|_| "Invalid saved pairing")?;
            if !valid_origin(&saved.origin) || saved.token.is_empty() {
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
        private_json(
            &bootstrap,
            &Bootstrap {
                code: &code,
                expires_at: expires,
            },
        )?;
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
        tokio::spawn(async move {
            tokio::select! {
                _ = tokio::time::sleep(ttl) => expire.clear(),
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
                saved.origin == origin
                    && authorization
                        .strip_prefix("Bearer ")
                        .is_some_and(|token| equal(token, &saved.token))
            })
    }

    pub(crate) fn stream(&self, origin: &str) -> Option<(String, watch::Receiver<u64>)> {
        let state = self.state.lock().unwrap();
        let saved = state
            .saved
            .as_ref()
            .filter(|saved| saved.origin == origin)?;
        Some((saved.token.clone(), self.rotated.subscribe()))
    }

    pub(crate) fn redeem(
        &self,
        origin: String,
        code: &str,
    ) -> Result<Credentials, (StatusCode, &'static str)> {
        let mut state = self.state.lock().unwrap();
        if !state
            .code
            .as_ref()
            .is_some_and(|expected| Instant::now() <= state.deadline && equal(code, expected))
        {
            return Err((
                StatusCode::FORBIDDEN,
                "Automatic pairing expired. Run agent-bridge stop, then agent-bridge start, then open the extension popup.",
            ));
        }
        let saved = Credentials {
            origin,
            token: random(32).map_err(|_| (StatusCode::INTERNAL_SERVER_ERROR, "Pairing failed"))?,
        };
        private_json(&self.credentials, &saved)
            .map_err(|_| (StatusCode::INTERNAL_SERVER_ERROR, "Cannot save pairing"))?;
        state.saved = Some(saved.clone());
        self.clear_locked(&mut state);
        self.rotated.send_modify(|version| *version += 1);
        Ok(saved)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[tokio::test]
    async fn pairing_expires_without_requests_and_preserves_saved_credentials() {
        let temp = tempfile::tempdir().unwrap();
        let home = temp.path();
        let saved = Credentials {
            origin: format!("chrome-extension://{}", "a".repeat(32)),
            token: "synthetic-saved-token".into(),
        };
        private_json(&home.join("pairing.json"), &saved).unwrap();
        let bytes = fs::read(home.join("pairing.json")).unwrap();
        let (_closing, shutdown) = watch::channel(false);
        let _pairing = Pairing::start(home, Duration::from_millis(20), shutdown).unwrap();
        assert!(home.join("extension/bridge-pairing.json").exists());
        tokio::time::sleep(Duration::from_millis(60)).await;
        assert!(!home.join("extension/bridge-pairing.json").exists());
        assert_eq!(fs::read(home.join("pairing.json")).unwrap(), bytes);
        assert_eq!(
            fs::metadata(home.join("pairing.json"))
                .unwrap()
                .permissions()
                .mode()
                & 0o777,
            0o600
        );
    }
}
