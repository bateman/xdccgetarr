//! A proof for docs/rust-port.md, not the port. See README.md.
//!
//! Usage: xg-proof <copy of xgobjects.sqlite> <ui/dist> <port>

mod irc;
mod model;
mod store;
mod web;

use std::sync::{Arc, Mutex, mpsc};
use std::time::{Duration, Instant};

use model::Model;
use store::{Store, Write};
use tokio::signal::unix::{SignalKind, signal};
use tokio::sync::broadcast;

/// XG sends an object at most once a second, and writes a batch at most every two.
const TICK: Duration = Duration::from_secs(1);
const HUB_BACKLOG: usize = 1024;

pub struct App {
    pub model: Mutex<Model>,
    pub hub: broadcast::Sender<Arc<str>>,
}

impl App {
    /// Sends what changed to the hub and to the writer of the store.
    fn tick(&self, writer: &mpsc::Sender<Vec<Write>>) {
        let mut model = self.model.lock().unwrap();
        let changed = std::mem::take(&mut model.changed);
        if self.hub.receiver_count() > 0 {
            for (&key, &added) in &changed {
                if let Some(message) = web::hub_message(&model, key, added) {
                    let _ = self.hub.send(message.into());
                }
            }
        }
        let batch: Vec<Write> = changed.keys().filter_map(|&key| store::row(&model, key)).collect();
        if !batch.is_empty() {
            let _ = writer.send(batch);
        }
    }
}

// one thread for everything but the writes: XG waits for the network nearly all the time
#[tokio::main(flavor = "current_thread")]
async fn main() -> Result<(), Box<dyn std::error::Error + Send + Sync>> {
    let started = Instant::now();
    let arguments: Vec<String> = std::env::args().skip(1).collect();
    let [store, ui, port] = &arguments[..] else {
        return Err("usage: xg-proof <copy of xgobjects.sqlite> <ui/dist> <port>".into());
    };
    let mut store = Store::open(store)?;
    let model = store.load()?;
    let servers: Vec<usize> = (0..model.servers.len())
        .filter(|&s| model.servers[s].common.enabled)
        .collect();
    eprintln!("store loaded after {} ms", started.elapsed().as_millis());

    let app = Arc::new(App {
        model: Mutex::new(model),
        hub: broadcast::channel(HUB_BACKLOG).0,
    });
    let (writer, batches) = mpsc::channel::<Vec<Write>>();
    let writes = std::thread::spawn(move || {
        for batch in batches {
            if let Err(error) = store.write(&batch) {
                eprintln!("store: {} changes are lost: {error}", batch.len());
            }
        }
    });

    let listener = tokio::net::TcpListener::bind(("127.0.0.1", port.parse::<u16>()?)).await?;
    for s in servers {
        tokio::spawn(irc::run(app.clone(), s));
    }
    let ticking = app.clone();
    let ticks = writer.clone();
    let ticker = tokio::spawn(async move {
        let mut interval = tokio::time::interval(TICK);
        loop {
            interval.tick().await;
            ticking.tick(&ticks);
        }
    });
    eprintln!(
        "listening on 127.0.0.1:{port} after {} ms",
        started.elapsed().as_millis()
    );

    let mut terminate = signal(SignalKind::terminate())?;
    let server = axum::serve(listener, web::router(app.clone(), ui));
    tokio::select! {
        result = server => result?,
        _ = terminate.recv() => {}
        _ = tokio::signal::ctrl_c() => {}
    }
    // the last batch, then the store closes
    ticker.abort();
    let _ = ticker.await;
    app.tick(&writer);
    drop(writer);
    writes.join().map_err(|_| "the writer failed")?;
    Ok(())
}
