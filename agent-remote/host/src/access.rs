use crate::now;
use anyhow::{Result, ensure};
use base64::{Engine, engine::general_purpose::URL_SAFE_NO_PAD};
use qrcode::{QrCode, render::unicode};
use serde_json::{Value, json};
use sha2::{Digest, Sha256};
use std::{
    fs::{self, File},
    io::ErrorKind,
    os::unix::fs::{DirBuilderExt, OpenOptionsExt},
    path::{Path, PathBuf},
};

pub struct Access(pub PathBuf);

fn digest(value: &str) -> String {
    format!("{:x}", Sha256::digest(value.as_bytes()))
}

impl Access {
    pub fn new(home: &Path) -> Result<Self> {
        let dir = home.join(".agent-remote");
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
    fn write(&self, name: &str, value: Value) -> Result<()> {
        let temp = tempfile::NamedTempFile::new_in(&self.0)?;
        serde_json::to_writer(temp.as_file(), &value)?;
        temp.persist(self.0.join(name))?;
        Ok(())
    }
    fn read(&self, name: &str) -> Result<Value> {
        match fs::read(self.0.join(name)) {
            Ok(bytes) => Ok(serde_json::from_slice(&bytes)?),
            Err(e) if e.kind() == ErrorKind::NotFound => Ok(json!({})),
            Err(e) => Err(e.into()),
        }
    }
    pub fn invite(&self) -> Result<String> {
        let _lock = self.lock()?;
        let code = URL_SAFE_NO_PAD.encode(rand::random::<[u8; 12]>());
        self.write(
            "invitation",
            json!({"hash":digest(&code),"expires":now()+300000}),
        )?;
        Ok(code)
    }
    pub fn pair(&self, code: &str) -> Result<Option<String>> {
        let _lock = self.lock()?;
        let invite = self.read("invitation")?;
        if code.is_empty()
            || invite["hash"] != digest(code)
            || invite["expires"].as_u64().unwrap_or(0) < now()
        {
            return Ok(None);
        }
        fs::remove_file(self.0.join("invitation"))?;
        let token = URL_SAFE_NO_PAD.encode(rand::random::<[u8; 32]>());
        let mut known = self.read("devices")?;
        known[digest(&token)] = json!(now());
        self.write("devices", known)?;
        Ok(Some(token))
    }
    pub fn allowed(&self, token: &str) -> bool {
        !token.is_empty()
            && self
                .read("devices")
                .is_ok_and(|devices| devices.get(digest(token)).is_some())
    }
    pub fn revoke(&self, token: Option<&str>) -> Result<()> {
        let _lock = self.lock()?;
        if let Some(token) = token {
            let mut devices = self.read("devices")?;
            if let Some(map) = devices.as_object_mut() {
                map.remove(&digest(token));
            }
            self.write("devices", devices)
        } else {
            let path = self.0.join("invitation");
            if path.try_exists()? {
                fs::remove_file(path)?;
            }
            self.write("devices", json!({}))
        }
    }
    pub async fn print_link(&self, target: Option<&str>) -> Result<()> {
        match target {
            Some("revoke") => {
                self.revoke(None)?;
                println!("All devices disconnected.");
            }
            Some("--tailscale") => {
                let ip = crate::tailnet::address(false).await?;
                let ca = crate::tailnet::Authority::load(self, ip)?;
                println!("https://{ip}:4189/#{}.{}", self.invite()?, ca.pin);
            }
            addr => {
                let url = reqwest::Url::parse(addr.unwrap_or("http://127.0.0.1:4188"))?;
                let origin = url.origin().ascii_serialization();
                ensure!(
                    url.scheme() == "https" || origin == "http://127.0.0.1:4188",
                    "Use HTTPS for remote connections."
                );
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
