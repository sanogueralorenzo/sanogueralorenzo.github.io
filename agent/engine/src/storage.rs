use anyhow::Result;
use serde::{Serialize, de::DeserializeOwned};
use std::{
    fs::{self, File},
    io::ErrorKind,
    os::unix::fs::{DirBuilderExt, OpenOptionsExt},
    path::{Path, PathBuf},
};

#[derive(Clone)]
pub struct Storage {
    pub dir: PathBuf,
}

impl Storage {
    pub fn new(home: &Path) -> Result<Self> {
        let dir = home.join(".agent");
        fs::DirBuilder::new()
            .recursive(true)
            .mode(0o700)
            .create(&dir)?;
        Ok(Self { dir })
    }
    pub fn lock(&self) -> Result<File> {
        let f = File::options()
            .create(true)
            .append(true)
            .mode(0o600)
            .open(self.dir.join("lock"))?;
        f.lock()?;
        Ok(f)
    }
    pub fn write(&self, name: &str, value: impl Serialize) -> Result<()> {
        let temp = tempfile::NamedTempFile::new_in(&self.dir)?;
        serde_json::to_writer(temp.as_file(), &value)?;
        temp.persist(self.dir.join(name))?;
        Ok(())
    }
    pub fn read<T: DeserializeOwned + Default>(&self, name: &str) -> Result<T> {
        match fs::read(self.dir.join(name)) {
            Ok(bytes) => Ok(serde_json::from_slice(&bytes)?),
            Err(e) if e.kind() == ErrorKind::NotFound => Ok(T::default()),
            Err(e) => Err(e.into()),
        }
    }
}
