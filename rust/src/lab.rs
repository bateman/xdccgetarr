//! What tools/lab/XgLab.cs is for the .NET version: XG on the lab's server, channel and API key.
//! Started by tools/lab/run.sh, in the folder of the build.
//!
//! Usage: xg-lab <irc host> <irc port> <channel> <api key guid> <web port>

use std::error::Error;
use std::path::{Path, PathBuf};

use tokio::sync::oneshot;
use uuid::Uuid;
use xg::model::NetDate;
use xg::store;

#[tokio::main(flavor = "current_thread")]
async fn main() -> Result<(), Box<dyn Error + Send + Sync>> {
    let arguments: Vec<String> = std::env::args().skip(1).collect();
    let [host, irc_port, channel, api_key, web_port] = &arguments[..] else {
        return Err("usage: xg-lab <irc host> <irc port> <channel> <api key guid> <web port>".into());
    };
    let folder = PathBuf::from(std::env::var("XDG_CONFIG_HOME")?).join("XG");
    std::fs::create_dir_all(&folder)?;
    let path = folder.join("xgobjects.sqlite");
    if !path.exists() {
        seed(&path, host, irc_port.parse()?, channel, &api_key.parse()?)?;
        println!("LAB seeded server {host}:{irc_port} {channel}");
    }

    let (quit, stop) = oneshot::channel();
    // a thread of its own, which the end of the process does not wait for
    std::thread::spawn(|| {
        for line in std::io::stdin().lines().map_while(Result::ok) {
            match line.trim() {
                "quit" => break,
                "" => {}
                other => println!("LAB command failed: the Rust version does not know '{other}' yet"),
            }
        }
        let _ = quit.send(());
    });
    println!("LAB started");
    let path = path.to_str().ok_or("the folder's name is not UTF-8")?;
    xg::run(path, "ui", web_port.parse()?, async { stop.await.unwrap_or(()) }).await
}

fn seed(path: &Path, host: &str, port: u16, channel: &str, api_key: &Uuid) -> Result<(), Box<dyn Error + Send + Sync>> {
    let store = store::create(path)?;
    let (server, never) = (Uuid::new_v4().to_string(), NetDate::NEVER.0);
    store.execute(
        "INSERT INTO server VALUES (?1, ?2, 1, ?3, ?3, ?4)",
        (&server, host, never, port),
    )?;
    store.execute(
        "INSERT INTO channel VALUES (?1, ?2, ?3, 1, ?4, ?4, NULL, 0, 0, NULL)",
        (Uuid::new_v4().to_string(), &server, channel, never),
    )?;
    store.execute(
        "INSERT INTO api_key VALUES (?1, 'lab', 1, ?2, ?2, 0, 0)",
        (api_key.to_string(), never),
    )?;
    Ok(())
}
