use agent_sessions::server::{Host, router};
use anyhow::{Context, Result};
use base64::{Engine, engine::general_purpose::URL_SAFE_NO_PAD};
use tokio::{io::AsyncReadExt, net::TcpListener};

#[tokio::main(worker_threads = 2)]
async fn main() -> Result<()> {
    let home = std::env::home_dir().context("Missing home directory.")?;
    let token = URL_SAFE_NO_PAD.encode(rand::random::<[u8; 32]>());
    let host = Host::native(home, &token)?;
    let listener = TcpListener::bind("127.0.0.1:0").await?;
    let url = format!("http://{}", listener.local_addr()?);
    println!("{}", serde_json::json!({"url":url,"token":token}));
    let mut input = tokio::io::stdin();
    tokio::select! {
        _ = host.engine.clone().run() => Ok(()),
        result = axum::serve(listener, router(host, None)) => result.map_err(Into::into),
        _ = input.read_u8() => Ok(()),
    }
}
