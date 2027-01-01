use serde_json::json;
use std::ffi::{CStr, CString, c_char, c_int};
use std::sync::LazyLock;
use tokio::{
    runtime::{Builder, Runtime},
    sync::Notify,
};
use voice_core::{Account, status, transcribe_once};

static RUNTIME: LazyLock<std::io::Result<Runtime>> =
    LazyLock::new(|| Builder::new_current_thread().enable_all().build());

#[unsafe(no_mangle)]
extern "C" fn voice_request() -> *mut Notify {
    Box::into_raw(Box::new(Notify::new()))
}

#[unsafe(no_mangle)]
unsafe extern "C" fn voice_cancel(request: *mut Notify) {
    unsafe { &*request }.notify_one();
}

#[unsafe(no_mangle)]
unsafe extern "C" fn voice_release(request: *mut Notify) {
    unsafe { drop(Box::from_raw(request)) }
}

#[unsafe(no_mangle)]
unsafe extern "C" fn voice_transcribe(
    request: *mut Notify,
    audio: *const u8,
    length: usize,
    token: *const c_char,
    workspace: *const c_char,
    originator: *const c_char,
    shorten: c_int,
) -> *mut c_char {
    let bytes = if length == 0 {
        Vec::new()
    } else {
        unsafe { std::slice::from_raw_parts(audio, length) }.to_vec()
    };
    let account = Account {
        token: unsafe { CStr::from_ptr(token) }
            .to_str()
            .unwrap_or_default(),
        workspace: unsafe { CStr::from_ptr(workspace) }
            .to_str()
            .unwrap_or_default(),
        originator: unsafe { CStr::from_ptr(originator) }
            .to_str()
            .unwrap_or_default(),
    };
    let response = match &*RUNTIME {
        Ok(rt) => rt.block_on(async {
            tokio::select! {
                biased;
                _ = unsafe { &*request }.notified() => json!({"error":"Cancelled"}),
                result = transcribe_once("audio/mp4", bytes.into(), shorten != 0, account) => match result {
                    Ok(result) => json!(result),
                    Err(error) => json!({"status":status(&error).unwrap_or_default(),"error":error.to_string()}),
                }
            }
        }),
        Err(_) => json!({"error":"Voice is unavailable."}),
    };
    CString::new(response.to_string()).unwrap().into_raw()
}

#[unsafe(no_mangle)]
unsafe extern "C" fn voice_free(result: *mut c_char) {
    unsafe { drop(CString::from_raw(result)) }
}
