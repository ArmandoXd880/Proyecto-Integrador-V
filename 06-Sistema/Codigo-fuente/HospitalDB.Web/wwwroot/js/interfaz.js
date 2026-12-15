const toggle = document.querySelector(".sidebar-toggle");
const shell = document.getElementById("portal-shell");

if (toggle && shell) {
    function updateSidebar(compact) {
        shell.classList.toggle("sidebar-collapsed", compact);
        toggle.setAttribute("aria-expanded", String(!compact));
        toggle.setAttribute("aria-label", compact ? "Expandir navegación" : "Contraer navegación");
    }

    updateSidebar(localStorage.getItem("hospitaldb-menu") === "compacto");
    toggle.addEventListener("click", () => {
        const compact = !shell.classList.contains("sidebar-collapsed");
        updateSidebar(compact);
        localStorage.setItem("hospitaldb-menu", compact ? "compacto" : "expandido");
    });
}

const passwordToggle = document.querySelector(".password-toggle");
if (passwordToggle) {
    const password = document.getElementById(passwordToggle.getAttribute("aria-controls"));
    passwordToggle.hidden = false;
    passwordToggle.addEventListener("click", () => {
        const show = password.type === "password";
        password.type = show ? "text" : "password";
        passwordToggle.setAttribute("aria-label", show ? "Ocultar contraseña" : "Mostrar contraseña");
    });
}
