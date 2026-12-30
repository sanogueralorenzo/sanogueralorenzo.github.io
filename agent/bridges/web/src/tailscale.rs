use anyhow::{Context, Result, ensure};
use rustix::process::{Pid, Signal, kill_process_group, test_kill_process_group};
use serde::{Deserialize, de::DeserializeOwned};
use std::{collections::HashMap, time::Duration};
use tokio::{
    process::Command,
    time::{Instant, sleep, timeout},
};

async fn query<T: DeserializeOwned>(args: &[&str]) -> Result<T> {
    let output = timeout(
        Duration::from_secs(5),
        Command::new("tailscale")
            .args(args)
            .kill_on_drop(true)
            .output(),
    )
    .await
    .context("Tailscale status timed out")??;
    ensure!(
        output.status.success(),
        "Tailscale status failed: {}",
        output.status
    );
    Ok(serde_json::from_slice(&output.stdout)?)
}

pub async fn address() -> Result<String> {
    #[derive(Deserialize)]
    #[serde(rename_all = "PascalCase")]
    struct Status {
        backend_state: String,
        #[serde(rename = "Self")]
        device: Option<Device>,
        cert_domains: Option<Vec<String>>,
    }
    #[derive(Deserialize)]
    struct Device {
        #[serde(rename = "DNSName")]
        dns_name: String,
    }
    let status: Status = query(&["status", "--json", "--peers=false"]).await?;
    ensure!(
        status.backend_state == "Running",
        "Connect to Tailscale first."
    );
    let dns = status
        .device
        .as_ref()
        .map(|d| d.dns_name.as_str())
        .context("Enable MagicDNS and HTTPS in Tailscale.")?
        .trim_end_matches('.');
    ensure!(
        !dns.is_empty()
            && status
                .cert_domains
                .is_some_and(|domains| domains.iter().any(|v| v == dns)),
        "Enable MagicDNS and HTTPS on this tailnet first."
    );
    Ok(format!("https://{dns}"))
}

pub struct Proxy {
    child: tokio::process::Child,
    group: Pid,
}

impl Proxy {
    pub async fn stop(mut self) {
        let _ = kill_process_group(self.group, Signal::INT);
        let _ = timeout(Duration::from_secs(2), async {
            let _ = self.child.wait().await;
            while test_kill_process_group(self.group).is_ok() {
                sleep(Duration::from_millis(20)).await;
            }
        })
        .await;
    }
}

impl Drop for Proxy {
    fn drop(&mut self) {
        let _ = kill_process_group(self.group, Signal::KILL);
    }
}

async fn start_proxy() -> Result<Proxy> {
    #[derive(Deserialize)]
    struct Serve {
        #[serde(rename = "TCP")]
        tcp: Option<HashMap<String, serde::de::IgnoredAny>>,
        #[serde(rename = "AllowFunnel")]
        funnel: Option<HashMap<String, bool>>,
        #[serde(rename = "Foreground")]
        foreground: Option<HashMap<String, Serve>>,
    }
    impl Serve {
        fn available(&self) -> bool {
            self.tcp
                .as_ref()
                .is_none_or(|ports| !ports.contains_key("443"))
                && self
                    .funnel
                    .as_ref()
                    .is_none_or(|rules| !rules.values().any(|v| *v))
                && self
                    .foreground
                    .as_ref()
                    .is_none_or(|configs| configs.values().all(Serve::available))
        }
    }
    address().await?;
    let config: Serve = query(&["serve", "status", "--json"]).await?;
    ensure!(
        config.available(),
        "Check existing Tailscale Serve or Funnel configuration before using port 443."
    );
    let child = Command::new("tailscale")
        .args(["serve", "http://127.0.0.1:4188"])
        .process_group(0)
        .spawn()?;
    let group = child
        .id()
        .and_then(|id| Pid::from_raw(id as i32))
        .context("Missing Tailscale PID.")?;
    Ok(Proxy { child, group })
}

pub async fn maintain(active: &mut Option<Proxy>) -> ! {
    let mut delay = 1;
    loop {
        match start_proxy().await {
            Ok(proxy) => {
                let started = Instant::now();
                let _ = active.insert(proxy).child.wait().await;
                *active = None;
                if started.elapsed() >= Duration::from_secs(5) {
                    delay = 1;
                }
                if delay == 1 {
                    eprintln!("Tailscale Serve ended. Retrying.");
                }
            }
            Err(error) if delay == 1 => eprintln!("Retrying Tailscale Serve: {error}"),
            Err(_) => {}
        }
        sleep(Duration::from_secs(delay)).await;
        delay = (delay * 2).min(30);
    }
}
