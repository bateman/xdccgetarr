# The proof as an image: one static binary and the web interface, nothing else.
# Build from the repository's root: docker build -f rust/Dockerfile .
# Both binaries are built on the builder's own platform, zig is the C compiler and linker.
FROM --platform=$BUILDPLATFORM python:3.14-slim-bookworm AS zig

# not 0.16 or later: their malloc is not musl's, and with 0.17.1 about 2 KB per connection were never given back
RUN pip install --no-cache-dir --target /zig ziglang==0.15.2


FROM --platform=$BUILDPLATFORM rust:1.100-slim-bookworm AS build

ARG TARGETARCH

COPY --from=zig /zig/ziglang/ /opt/zig/

ENV PATH=/opt/zig:$PATH

RUN cargo install --locked cargo-zigbuild@0.25.1

WORKDIR /src

COPY rust/ ./

RUN case "$TARGETARCH" in amd64) arch=x86_64 ;; arm64) arch=aarch64 ;; esac \
 && rustup target add $arch-unknown-linux-musl \
 && cargo zigbuild --release --locked --target $arch-unknown-linux-musl \
 && cp target/$arch-unknown-linux-musl/release/xg-proof /xg-proof


FROM --platform=$BUILDPLATFORM node:26.15.1-bookworm-slim AS ui

WORKDIR /ui

COPY ui/package.json ui/package-lock.json ui/.npmrc ./

RUN npm ci --no-audit --no-fund

COPY ui/ ./

RUN npm run build


FROM scratch

COPY --from=build /xg-proof /xg-proof

COPY --from=ui /ui/dist/ /ui/

USER 99:100

ENTRYPOINT ["/xg-proof"]
