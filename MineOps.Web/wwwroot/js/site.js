document.addEventListener("DOMContentLoaded", function () {
    const sidebar = document.getElementById("appSidebar");
    const backdrop = document.querySelector("[data-sidebar-close]");

    document.querySelectorAll("[data-sidebar-toggle]").forEach(function (button) {
        button.addEventListener("click", function () {
            sidebar.classList.toggle("open");
            backdrop.classList.toggle("show");
        });
    });

    if (backdrop) {
        backdrop.addEventListener("click", function () {
            sidebar.classList.remove("open");
            backdrop.classList.remove("show");
        });
    }

    document.querySelectorAll("[data-confirm]").forEach(function (element) {
        element.addEventListener("click", function (event) {
            const message = element.getAttribute("data-confirm") || "Are you sure?";
            if (!window.confirm(message)) {
                event.preventDefault();
            }
        });
    });

    window.setTimeout(function () {
        document.querySelectorAll(".app-alert").forEach(function (alert) {
            const instance = window.bootstrap && window.bootstrap.Alert.getOrCreateInstance(alert);
            if (instance) {
                instance.close();
            }
        });
    }, 7000);
});
