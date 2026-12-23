use ed25519_dalek::{Signer, SigningKey};
use sha2::{Digest, Sha256};
use std::{
    fs,
    io::{self, Read},
    path::PathBuf,
};
fn main() {
    let mut seed = [0; 32];
    io::stdin().read_exact(&mut seed).unwrap();
    let key = SigningKey::from_bytes(&seed);
    let args: Vec<_> = std::env::args().collect();
    if args.len() == 2 {
        fs::write(&args[1], key.verifying_key().as_bytes()).unwrap();
        return;
    }
    let dir = PathBuf::from(&args[1]);
    assert_eq!(
        fs::read("public.key").unwrap(),
        key.verifying_key().as_bytes()
    );
    let hash = Sha256::digest(fs::read(dir.join("LightTools.exe")).unwrap());
    let msg = format!("gpalw/LightTools win-x64 {} {:x}", args[2], hash);
    let mut signed = key.sign(msg.as_bytes()).to_bytes().to_vec();
    signed.extend(msg.as_bytes());
    fs::write(dir.join("channel.bin"), signed).unwrap();
}
