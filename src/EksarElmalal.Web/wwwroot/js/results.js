const button = document.getElementById("share");
const status = document.getElementById("share-status");
const url = location.href;

// Clipboard and sharing only exist on secure origins, so the button appears only where it works.
button.hidden = !(navigator.share || navigator.clipboard);
button.addEventListener("click", async () => {
    try {
        if (navigator.share) {
            await navigator.share({ title: document.title, url });
        } else {
            await navigator.clipboard.writeText(url);
            status.textContent = "الرابط اتنسخ.";
        }
    } catch (error) {
        if (error.name !== "AbortError") status.textContent = "المشاركة منفعتش. انسخ الرابط من فوق.";
    }
});
