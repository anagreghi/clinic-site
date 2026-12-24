// Loaded from index.html as a file: the Content-Security-Policy allows no inline script.

// GitHub Pages can't send frame-ancestors or X-Frame-Options, so the page refuses to be shown inside another site
if (window.top !== window.self) {
    document.documentElement.style.display = "none";
}

// called from C# (IJSRuntime) to scroll to a section
window.scrollToSection = function (id) {
    var el = document.getElementById(id);
    if (el) el.scrollIntoView({ behavior: "smooth", block: "start" });
};
