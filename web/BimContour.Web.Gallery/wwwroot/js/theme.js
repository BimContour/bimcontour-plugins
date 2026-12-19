window.bimContourTheme = {
    set(theme) {
        if (window.Blazor?.theme?.setThemeMode) {
            window.Blazor.theme.setThemeMode(theme);
        }

        if (theme === 'dark') {
            document.body.dataset.theme = 'dark';
            return;
        }

        delete document.body.dataset.theme;
    }
};
