use crate::now;
use anyhow::{Result, ensure};
use base64::{Engine, engine::general_purpose::URL_SAFE_NO_PAD};
use qrcode::{QrCode, render::unicode};
use serde::{Deserialize, Serialize, de::DeserializeOwned};
use sha2::{Digest, Sha256};
use std::{
    collections::HashMap,
    fs::{self, File},
    io::{ErrorKind, Read},
    os::unix::fs::{DirBuilderExt, MetadataExt, OpenOptionsExt},
    path::{Path, PathBuf},
};

#[derive(Default, Deserialize, Serialize)]
struct Invitation {
    hash: String,
    expires: u64,
}

type Devices = HashMap<String, u64>;

#[derive(Clone)]
pub struct Access(pub PathBuf);

pub struct Device {
    path: PathBuf,
    pub id: String,
    verified: Option<fs::Metadata>,
}

impl Device {
    pub fn allowed(&mut self) -> bool {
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
        let dir = home.join(".agent");
        fs::DirBuilder::new()
            .recursive(true)
            .mode(0o700)
            .create(&dir)?;
        Ok(Self(dir))
    }
    pub fn lock(&self) -> Result<File> {
        let f = File::options()
            .create(true)
            .append(true)
            .mode(0o600)
            .open(self.0.join("lock"))?;
        f.lock()?;
        Ok(f)
    }
    pub fn write(&self, name: &str, value: impl Serialize) -> Result<()> {
        let temp = tempfile::NamedTempFile::new_in(&self.0)?;
        serde_json::to_writer(temp.as_file(), &value)?;
        temp.persist(self.0.join(name))?;
        Ok(())
    }
    pub fn read<T: DeserializeOwned + Default>(&self, name: &str) -> Result<T> {
        match fs::read(self.0.join(name)) {
            Ok(bytes) => Ok(serde_json::from_slice(&bytes)?),
            Err(e) if e.kind() == ErrorKind::NotFound => Ok(T::default()),
            Err(e) => Err(e.into()),
        }
    }
    pub fn imported_draft(&self, consumed: Option<&str>) -> Result<String> {
        let _guard = self.lock()?;
        let path = self.0.join("unsent-draft.txt");
        let draft = match fs::read_to_string(&path) {
            Ok(text) => text,
            Err(error) if error.kind() == ErrorKind::NotFound => return Ok(String::new()),
            Err(error) => return Err(error.into()),
        };
        if !draft.is_empty() && consumed == Some(draft.as_str()) {
            fs::remove_file(path)?;
        }
        Ok(draft)
    }

    pub fn invite(&self) -> Result<String> {
        let _lock = self.lock()?;
        let code = URL_SAFE_NO_PAD.encode(rand::random::<[u8; 12]>());
        self.write(
            "invitation",
            Invitation {
                hash: digest(&code),
                expires: now() + 300000,
            },
        )?;
        Ok(code)
    }
    pub fn pair(&self, code: &str) -> Result<Option<String>> {
        let _lock = self.lock()?;
        let invite: Invitation = self.read("invitation")?;
        if code.is_empty() || invite.hash != digest(code) || invite.expires < now() {
            return Ok(None);
        }
        fs::remove_file(self.0.join("invitation"))?;
        let token = URL_SAFE_NO_PAD.encode(rand::random::<[u8; 32]>());
        let mut known: Devices = self.read("devices")?;
        known.insert(digest(&token), now());
        self.write("devices", known)?;
        Ok(Some(token))
    }
    pub fn device(&self, token: &str) -> Device {
        Device {
            path: self.0.join("devices"),
            id: if token.is_empty() {
                String::new()
            } else {
                digest(token)
            },
            verified: None,
        }
    }
    pub fn revoke(&self, token: Option<&str>) -> Result<()> {
        let _lock = self.lock()?;
        self.remove_notifications(token.map(digest).as_deref())?;
        if let Some(token) = token {
            let mut devices: Devices = self.read("devices")?;
            devices.remove(&digest(token));
            self.write("devices", devices)
        } else {
            let path = self.0.join("invitation");
            if path.try_exists()? {
                fs::remove_file(path)?;
            }
            self.write("devices", Devices::new())
        }
    }
    pub async fn print_link(&self, target: Option<&str>) -> Result<()> {
        match target {
            Some("revoke") => {
                self.revoke(None)?;
                println!("All devices disconnected.");
            }
            _ => {
                let origin = if target == Some("--tailscale") {
                    crate::tailscale::address().await?
                } else {
                    "http://127.0.0.1:4188".into()
                };
                let link = format!("{origin}/#{}", self.invite()?);
                println!(
                    "{}",
                    QrCode::new(&link)?.render::<unicode::Dense1x2>().build()
                );
                println!("Single use, expires in five minutes.\n{link}");
            }
        }
        Ok(())
    }
}
