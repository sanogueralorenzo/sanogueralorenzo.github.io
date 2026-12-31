use agent_engine::{Storage, now};
use anyhow::{Result, ensure};
use base64::{Engine, engine::general_purpose::URL_SAFE_NO_PAD};
use serde::{Deserialize, Serialize};
use sha2::{Digest, Sha256};
use std::{
    collections::HashMap,
    fs::{self, File},
    io::Read,
    os::unix::fs::MetadataExt,
    path::{Path, PathBuf},
};

#[derive(Default, Deserialize, Serialize)]
struct Invitation {
    hash: String,
    expires: u64,
}

type Devices = HashMap<String, u64>;

#[derive(Clone)]
pub struct Access {
    pub(crate) native: Option<String>,
    pub storage: Storage,
}

pub struct Device {
    path: PathBuf,
    pub id: String,
    trusted: Option<bool>,
    verified: Option<fs::Metadata>,
}

impl Device {
    pub fn allowed(&mut self) -> bool {
        if let Some(trusted) = self.trusted {
            return trusted;
        }
        if self.id.is_empty() {
            return false;
        }
        if let Some(previous) = &self.verified
            && let Ok(current) = fs::metadata(&self.path)
            && current.dev() == previous.dev()
            && current.ino() == previous.ino()
            && current.ctime() == previous.ctime()
            && current.ctime_nsec() == previous.ctime_nsec()
            && current.len() == previous.len()
        {
            return true;
        }
        self.verified = self.verify().ok();
        self.verified.is_some()
    }

    fn verify(&self) -> Result<fs::Metadata> {
        let mut file = File::open(&self.path)?;
        let metadata = file.metadata()?;
        let mut bytes = Vec::new();
        file.read_to_end(&mut bytes)?;
        let devices: HashMap<&str, u64> = serde_json::from_slice(&bytes)?;
        ensure!(
            devices.contains_key(self.id.as_str()),
            "Device unavailable."
        );
        Ok(metadata)
    }
}

fn digest(value: &str) -> String {
    format!("{:x}", Sha256::digest(value.as_bytes()))
}

impl Access {
    pub fn new(home: &Path) -> Result<Self> {
        Ok(Self {
            native: None,
            storage: Storage::new(home)?,
        })
    }
    pub fn native(home: &Path, token: &str) -> Result<Self> {
        ensure!(!token.is_empty(), "Missing credential.");
        Ok(Self {
            native: Some(digest(token)),
            ..Self::new(home)?
        })
    }
    pub fn invite(&self) -> Result<String> {
        let _lock = self.storage.lock()?;
        let code = URL_SAFE_NO_PAD.encode(rand::random::<[u8; 12]>());
        self.storage.write(
            "invitation",
            Invitation {
                hash: digest(&code),
                expires: now() + 300000,
            },
        )?;
        Ok(code)
    }
    pub fn pair(&self, code: &str) -> Result<Option<String>> {
        let _lock = self.storage.lock()?;
        let invite: Invitation = self.storage.read("invitation")?;
        if code.is_empty() || invite.hash != digest(code) || invite.expires < now() {
            return Ok(None);
        }
        fs::remove_file(self.storage.dir.join("invitation"))?;
        let token = URL_SAFE_NO_PAD.encode(rand::random::<[u8; 32]>());
        let mut known: Devices = self.storage.read("devices")?;
        known.insert(digest(&token), now());
        self.storage.write("devices", known)?;
        Ok(Some(token))
    }
    pub fn device(&self, token: &str) -> Device {
        Device {
            trusted: self.native.as_ref().map(|expected| {
                use subtle::ConstantTimeEq;
                expected.as_bytes().ct_eq(digest(token).as_bytes()).into()
            }),
            path: self.storage.dir.join("devices"),
            id: if token.is_empty() {
                String::new()
            } else {
                digest(token)
            },
            verified: None,
        }
    }
    #[cfg(feature = "browser")]
    pub fn revoke(&self, token: Option<&str>) -> Result<()> {
        let _lock = self.storage.lock()?;
        self.remove_notifications(token.map(digest).as_deref())?;
        if let Some(token) = token {
            let mut devices: Devices = self.storage.read("devices")?;
            devices.remove(&digest(token));
            self.storage.write("devices", devices)
        } else {
            let path = self.storage.dir.join("invitation");
            if path.try_exists()? {
                fs::remove_file(path)?;
            }
            self.storage.write("devices", Devices::new())
        }
    }
}
