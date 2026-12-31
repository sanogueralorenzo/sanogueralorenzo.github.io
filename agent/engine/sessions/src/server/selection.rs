use anyhow::Result;
use serde::{Deserialize, Serialize};
use std::{
    fs, io,
    os::unix::fs::{DirBuilderExt, FileTypeExt},
    os::unix::net::UnixDatagram,
    path::{Path, PathBuf},
    time::{SystemTime, UNIX_EPOCH},
};
use tokio::{net, sync::watch, task::JoinHandle};

#[derive(Clone, Default, Deserialize, Serialize)]
pub(super) struct Selection {
    pub session: String,
    pub revision: u64,
}

impl Selection {
    pub fn new(session: String) -> Self {
        let revision = SystemTime::now()
            .duration_since(UNIX_EPOCH)
            .unwrap_or_default()
            .as_micros() as u64;
        Self { session, revision }
    }

    fn apply(&self, state: &watch::Sender<Self>) -> bool {
        state.send_if_modified(|current| {
            if self.revision <= current.revision {
                return false;
            }
            *current = self.clone();
            true
        })
    }
}

pub(super) struct Selections {
    state: watch::Sender<Selection>,
    socket: UnixDatagram,
    path: PathBuf,
    listener: JoinHandle<()>,
}

impl Selections {
    pub fn new(root: &Path) -> Result<Self> {
        let dir = root.join("selection");
        fs::DirBuilder::new()
            .recursive(true)
            .mode(0o700)
            .create(&dir)?;
        let path = dir.join(format!("{:x}.sock", rand::random::<u64>()));
        let socket = UnixDatagram::bind(&path)?;
        socket.set_nonblocking(true)?;
        let incoming = net::UnixDatagram::from_std(socket.try_clone()?)?;
        let state = watch::Sender::new(Selection::default());
        let listener = tokio::spawn(listen(incoming, dir, state.clone()));
        let peers = Self {
            state,
            socket,
            path,
            listener,
        };
        peers.broadcast(b"?");
        Ok(peers)
    }

    pub fn current(&self) -> String {
        self.state.borrow().session.clone()
    }

    pub fn subscribe(&self) -> watch::Receiver<Selection> {
        self.state.subscribe()
    }

    pub fn publish(&self, selection: Selection) {
        if selection.apply(&self.state) {
            self.broadcast(&serde_json::to_vec(&selection).unwrap());
        }
    }

    pub fn archived(&self, key: &str) {
        let cleared = Selection::new(String::new());
        if self.state.borrow().session == key {
            self.publish(cleared);
        }
    }

    fn broadcast(&self, data: &[u8]) {
        let Ok(peers) = fs::read_dir(self.path.parent().unwrap()) else {
            return;
        };
        for peer in peers.flatten() {
            let path = peer.path();
            if path != self.path
                && peer.file_type().is_ok_and(|ty| ty.is_socket())
                && let Err(e) = self.socket.send_to(data, &path)
                && e.kind() == io::ErrorKind::ConnectionRefused
            {
                let _ = fs::remove_file(path);
            }
        }
    }
}

async fn listen(socket: net::UnixDatagram, dir: PathBuf, state: watch::Sender<Selection>) {
    let mut data = [0; 2048];
    while let Ok((n, from)) = socket.recv_from(&mut data).await {
        let Some(peer) = from.as_pathname().filter(|p| p.parent() == Some(&dir)) else {
            continue;
        };
        if &data[..n] == b"?" {
            let current = state.borrow().clone();
            if current.revision != 0 {
                let _ = socket
                    .send_to(&serde_json::to_vec(&current).unwrap(), peer)
                    .await;
            }
        } else if let Ok(selection) = serde_json::from_slice::<Selection>(&data[..n]) {
            selection.apply(&state);
        }
    }
}

impl Drop for Selections {
    fn drop(&mut self) {
        self.listener.abort();
        let _ = fs::remove_file(&self.path);
    }
}
