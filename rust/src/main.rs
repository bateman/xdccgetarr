//! Usage: xg <copy of xgobjects.sqlite> <ui/dist> <port>

// one thread for everything but the writes: XG waits for the network nearly all the time
#[tokio::main(flavor = "current_thread")]
async fn main() -> Result<(), Box<dyn std::error::Error + Send + Sync>> {
    let arguments: Vec<String> = std::env::args().skip(1).collect();
    let [store, ui, port] = &arguments[..] else {
        return Err("usage: xg <copy of xgobjects.sqlite> <ui/dist> <port>".into());
    };
    xg::run(store, ui, port.parse()?, std::future::pending()).await
}
