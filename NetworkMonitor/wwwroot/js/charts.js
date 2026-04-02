/**
 * NetworkMonitor — Chart.js helpers
 * Manages real-time line charts for traffic and packet rate.
 */

window.nmCharts = (() => {
    const instances = {};
    const MAX_POINTS = 60;

    const COLORS = {
        green:  { border: '#3fb950', bg: 'rgba(63,185,80,0.12)' },
        blue:   { border: '#58a6ff', bg: 'rgba(88,166,255,0.12)' },
        yellow: { border: '#d29922', bg: 'rgba(210,153,34,0.12)' },
        cyan:   { border: '#39d5e7', bg: 'rgba(57,213,231,0.12)' },
    };

    function createChart(canvasId, label, color) {
        const ctx = document.getElementById(canvasId);
        if (!ctx) return null;

        const c = COLORS[color] || COLORS.green;
        const chart = new Chart(ctx, {
            type: 'line',
            data: {
                labels: [],
                datasets: [{
                    label,
                    data: [],
                    borderColor: c.border,
                    backgroundColor: c.bg,
                    borderWidth: 2,
                    pointRadius: 0,
                    fill: true,
                    tension: 0.4,
                }]
            },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                animation: { duration: 200 },
                scales: {
                    x: {
                        ticks: {
                            color: '#8b949e',
                            maxTicksLimit: 8,
                            font: { size: 11 }
                        },
                        grid: { color: 'rgba(48,54,61,0.6)' }
                    },
                    y: {
                        beginAtZero: true,
                        ticks: {
                            color: '#8b949e',
                            font: { size: 11 }
                        },
                        grid: { color: 'rgba(48,54,61,0.6)' }
                    }
                },
                plugins: {
                    legend: {
                        labels: { color: '#8b949e', font: { size: 11 } }
                    },
                    tooltip: {
                        backgroundColor: '#1c2128',
                        borderColor: '#30363d',
                        borderWidth: 1,
                        titleColor: '#e6edf3',
                        bodyColor: '#8b949e',
                    }
                }
            }
        });

        instances[canvasId] = chart;
        return chart;
    }

    function addPoint(canvasId, label, value) {
        const chart = instances[canvasId];
        if (!chart) return;

        chart.data.labels.push(label);
        chart.data.datasets[0].data.push(value);

        if (chart.data.labels.length > MAX_POINTS) {
            chart.data.labels.shift();
            chart.data.datasets[0].data.shift();
        }

        chart.update('none'); // No animation for perf
    }

    return {
        initTraffic:    (id) => createChart(id, 'KB/s', 'green'),
        initPacketRate: (id) => createChart(id, 'Pkt/s', 'cyan'),
        addPoint,
    };
})();
