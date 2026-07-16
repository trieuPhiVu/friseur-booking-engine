module.exports = {
    content: [
        "./Pages/**/*.razor",
        "./Shared/**/*.razor",
        "./Components/**/*.razor",
        "./wwwroot/index.html",
        "./**/*.html"
    ],
    theme: {
        extend: {
            fontFamily: {
                // Khai báo font Syne cho tiêu đề
                title: ['Syne', 'sans-serif'],
                // Khai báo font Plus Jakarta Sans cho chữ thường
                sans: ['Plus Jakarta Sans', 'sans-serif'],
            },
        },
    },
    plugins: [],
}