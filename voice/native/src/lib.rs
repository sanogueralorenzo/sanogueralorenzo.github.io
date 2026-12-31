use serde_json::json;
use std::ffi::{CStr, CString, c_char, c_int};
use voice_core::{Account, status, transcribe_once};

#[unsafe(no_mangle)]
unsafe extern "C" fn voice_transcribe(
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
    let runtime = tokio::runtime::Builder::new_current_thread()
        .enable_all()
        .build();
    let response = match runtime {
        Ok(rt) => match rt.block_on(transcribe_once(
            if cfg!(target_os = "macos") {
                "audio/wav"
            } else {
                "audio/mp4"
            },
            bytes.into(),
            shorten != 0,
            account,
        )) {
            Ok(result) => json!(result),
            Err(error) => {
                json!({"status":status(&error).unwrap_or_default(),"error":error.to_string()})
            }
        },
        Err(_) => json!({"error":"Voice is unavailable."}),
    };
    CString::new(response.to_string()).unwrap().into_raw()
}

#[unsafe(no_mangle)]
unsafe extern "C" fn voice_free(result: *mut c_char) {
    unsafe { drop(CString::from_raw(result)) }
}
