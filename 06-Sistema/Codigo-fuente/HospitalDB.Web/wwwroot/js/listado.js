const currentList = document.getElementById("listado-vivo");
let isRefreshing = false;

async function refreshRecords() {
    if (!currentList || document.hidden || isRefreshing) return;
    isRefreshing = true;
    try {
        const response = await fetch(window.location.href, { cache: "no-store" });
        if (response.redirected && new URL(response.url).origin === window.location.origin) {
            window.location.replace(response.url);
            return;
        }
        if (!response.ok) return;
        const refreshedPage = new DOMParser().parseFromString(await response.text(), "text/html");
        const contextLabels = ".engine-chip, .account-menu small, .page-header .primary";
        const contextText = (page) => Array.from(page.querySelectorAll(contextLabels), element => element.textContent.trim()).join("|");
        if (contextText(refreshedPage) !== contextText(document)) {
            window.location.reload();
            return;
        }
        const updatedList = refreshedPage.getElementById("listado-vivo");
        if (!updatedList || updatedList.innerHTML === currentList.innerHTML || currentList.contains(document.activeElement)) return;

        const scroll = currentList.querySelector(".data-scroll")?.scrollLeft ?? 0;
        currentList.replaceChildren(...updatedList.childNodes);
        const table = currentList.querySelector(".data-scroll");
        if (table) table.scrollLeft = scroll;
    } catch {
        // Keep the visible page while the connection recovers.
    } finally {
        isRefreshing = false;
    }
}

window.setInterval(refreshRecords, 15000);
