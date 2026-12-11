// Google / GitHub / Facebook sign-in through Firebase. Returns { token } (a Firebase ID token for the server to check) or { error }.
import { initializeApp } from "https://www.gstatic.com/firebasejs/10.12.2/firebase-app.js";
import {
    getAuth, signInWithPopup, signInWithCredential, signOut, GoogleAuthProvider, GithubAuthProvider, FacebookAuthProvider
} from "https://www.gstatic.com/firebasejs/10.12.2/firebase-auth.js";

// Google's own button (Google Identity Services): Chrome shows its quick account picker, with no Firebase pop-up page.
// The Google ID token is then exchanged with Firebase, so the server still receives a Firebase ID token.
export async function renderGoogle(config, clientId, el, dotnet, dark) {
    preload(config);
    await loadScript("https://accounts.google.com/gsi/client");
    google.accounts.id.initialize({
        client_id: clientId,
        ux_mode: "popup",
        use_fedcm_for_button: true,
        callback: async (response) => {
            await dotnet.invokeMethodAsync("OnGoogleStarted");
            try {
                const result = await signInWithCredential(auth, GoogleAuthProvider.credential(response.credential));
                const token = await result.user.getIdToken();
                await signOut(auth);
                await dotnet.invokeMethodAsync("OnGoogleResult", token, null);
            } catch (e) {
                await dotnet.invokeMethodAsync("OnGoogleResult", null, e?.code || "unknown");
            }
        }
    });
    el.replaceChildren();
    google.accounts.id.renderButton(el, {
        type: "standard", size: "large", shape: "rectangular", text: "continue_with", logo_alignment: "center", locale: "en",
        theme: dark ? "filled_black" : "outline",
        width: Math.max(200, Math.min(400, Math.floor(el.getBoundingClientRect().width)))
    });
}

function loadScript(src) {
    if (document.querySelector(`script[src="${src}"]`)) {
        return window.google?.accounts?.id ? Promise.resolve() : new Promise(r => document.querySelector(`script[src="${src}"]`).addEventListener("load", r, { once: true }));
    }
    return new Promise((resolve, reject) => {
        const s = document.createElement("script");
        s.src = src;
        s.async = true;
        s.onload = resolve;
        s.onerror = () => reject(new Error("Could not load " + src));
        document.head.appendChild(s);
    });
}

let auth;

// Called when the page opens, so a click can open the pop-up at once (a late window.open gets blocked).
export function preload(config) {
    auth ??= getAuth(initializeApp(config));
}

export async function signIn(config, providerName) {
    preload(config);
    let provider;
    if (providerName === "github") {
        provider = new GithubAuthProvider();
        provider.addScope("user:email");
    } else if (providerName === "facebook") {
        provider = new FacebookAuthProvider();
        provider.addScope("email");
    } else {
        provider = new GoogleAuthProvider();
        provider.setCustomParameters({ prompt: "select_account" });
    }
    try {
        const result = await signInWithPopup(auth, provider);
        const token = await result.user.getIdToken();
        // Our server issues its own session, so the Firebase one is not kept.
        await signOut(auth);
        return { token };
    } catch (e) {
        return { error: e?.code || "unknown" };
    }
}
