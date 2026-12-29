// DevLogDashboard 前端应用

const API_BASE = 'api';
const ONE_HOUR_MS = 60 * 60 * 1000;
const DEFAULT_PAGE_SIZE = 50;

// 状态
let currentPage = 1;
let currentTab = 'logs';
let currentFilters = {
    keyword: '',
    level: '',
    startTime: null,
    endTime: null
};
let listRequest;
const levels = ['Trace', 'Debug', 'Information', 'Warning', 'Error', 'Critical'];
const datePicker = document.getElementById('datePicker');
const modal = document.getElementById('logDetailModal');

// 仅票据页面启用会话，普通页面继续使用浏览器原有的 Basic 认证行为。
const dashboardFetch = createDashboardFetch();
let statusTimer;

function createDashboardFetch() {
    const meta = document.querySelector('meta[name="dashboard-session"]');
    if (!meta) return window.fetch.bind(window);

    let token = meta.content;
    meta.remove();
    const url = new URL(location.href);
    if (!url.pathname.endsWith('/')) url.pathname += '/';
    for (const key of [...url.searchParams.keys()]) {
        if (key.toLowerCase() === 'ticket') url.searchParams.delete(key);
    }
    url.searchParams.set('resume', '1');
    history.replaceState(null, '', url);

    const storageKey = 'DevLogDashboard.Session:' + url.pathname;
    try {
        if (token) {
            sessionStorage.setItem(storageKey, token);
        } else {
            token = sessionStorage.getItem(storageKey);
        }
    } catch {
        // 跨站内嵌或存储配额受限时，本次页面仍可使用内存中的令牌。
    }

    function endSession() {
        window.clearInterval(statusTimer);
        listRequest?.abort();
        const message = document.createElement('p');
        message.setAttribute('role', 'alert');
        message.textContent = '登录会话不可用，请从管理后台重新打开日志面板。';
        document.body.replaceChildren(message);
    }

    if (!token) {
        document.addEventListener('DOMContentLoaded', endSession);
        return null;
    }

    return async (path, options) => {
        if (!token) throw new Error("登录会话不可用");
        const response = await fetch(path, {
            ...options,
            credentials: 'omit',
            mode: 'same-origin',
            redirect: 'error',
            headers: { Authorization: 'Bearer ' + token }
        });
        if (response.status === 401 && token) {
            try {
                // 同一标签页的其他面板可能已写入更新的会话。
                if (sessionStorage.getItem(storageKey) === token) sessionStorage.removeItem(storageKey);
            } catch {
                // 存储不可用时只清除内存。
            }
            token = null;
            endSession();
        }
        return response;
    };
}

// 初始化
applyDashboardLayout();
document.addEventListener('DOMContentLoaded', () => {
    if (!dashboardFetch) return;
    initEventListeners();
    initDateTimeRange(); // 先使用客户端时间初始化
    loadList();
    refreshDashboardStatus(true);
    statusTimer = window.setInterval(() => refreshDashboardStatus(false), 10000);
});

function applyDashboardLayout() {
    const params = new URLSearchParams(location.search);
    const embedded = params.get('embed') === 'true';
    const showLogo = params.get('showLogo');
    document.body.classList.toggle('embedded', embedded);
    document.querySelector('.brand').hidden = showLogo === 'false' || (embedded && showLogo !== 'true');

    const requestedColor = params.get('headerColor')?.toLowerCase() ?? '';
    const validColor = requestedColor === 'transparent' || /^[0-9a-f]{6}$/.test(requestedColor);
    if (!validColor && !embedded) return;

    const color = validColor ? requestedColor : 'ffffff';
    const header = document.querySelector('.header');
    header.style.backgroundColor = color === 'transparent' ? color : '#' + color;
    if (color === 'transparent' || color === 'ffffff') {
        header.classList.add('light-header');
    } else {
        header.classList.add('custom-header');
        header.style.color = headerTextColor(color);
    }
}

// 根据 sRGB 相对亮度，选取与背景对比度更高的黑色或白色。
function headerTextColor(color) {
    const [r, g, b] = color.match(/../g).map(hex => {
        const channel = parseInt(hex, 16) / 255;
        return channel <= 0.04045 ? channel / 12.92 : ((channel + 0.055) / 1.055) ** 2.4;
    });
    return 0.2126 * r + 0.7152 * g + 0.0722 * b > 0.179 ? '#000' : '#fff';
}

// 初始化事件监听
function initEventListeners() {
    const tabs = Array.from(document.querySelectorAll('.tab'));
    tabs.forEach(tab => {
        tab.addEventListener('click', () => switchTab(tab.dataset.tab));
        tab.addEventListener('keydown', event => {
            if (event.key === 'ArrowLeft' || event.key === 'ArrowRight') {
                const other = tabs.find(item => item !== tab);
                other.focus();
                other.click();
            }
        });
    });

    document.addEventListener('click', event => {
        if (!datePicker.contains(event.target)) datePicker.open = false;
    });
    modal.querySelector('.btn-close').addEventListener('click', () => modal.close());
    modal.addEventListener('click', event => {
        if (event.target === modal) modal.close();
    });

    // 搜索
    document.getElementById('btnSearch').addEventListener('click', performSearch);
    document.getElementById('searchInput').addEventListener('keypress', (e) => {
        if (e.key === 'Enter') performSearch();
    });

    // 刷新
    document.getElementById('btnRefresh').addEventListener('click', loadList);

    // 键盘快捷键
    document.addEventListener('keydown', (e) => {
        // Ctrl+R 或 Cmd+R 刷新
        if ((e.ctrlKey || e.metaKey) && e.key === 'r') {
            e.preventDefault();
            loadList();
        }
        if (e.key === 'Escape' && datePicker.open) {
            datePicker.open = false;
            datePicker.querySelector('summary').focus();
        }
    });

    // 筛选条件变化
    document.getElementById('ddlLevel').addEventListener('change', () => {
        currentFilters.level = document.getElementById('ddlLevel').value;
        currentPage = 1;
        if (currentTab === 'logs') loadList();
    });

    // 日期范围
    document.getElementById('btnDateRange').addEventListener('click', () => {
        currentFilters.startTime = document.getElementById('txtStartTime').value || null;
        currentFilters.endTime = document.getElementById('txtEndTime').value || null;
        updateRangeSelection(null);
        datePicker.querySelector('summary').focus();
        currentPage = 1;
        loadList();
    });

    // 快捷日期选择
    document.querySelectorAll('.btn-quick-date').forEach(btn => {
        btn.addEventListener('click', () => {
            const now = new Date();
            const minutes = Number(btn.dataset.minutes || btn.dataset.hours * 60);
            const startTime = new Date(now.getTime() - minutes * 60 * 1000);
            updateRangeSelection(btn);

            document.getElementById('txtStartTime').value = formatDateTimeLocal(startTime);
            document.getElementById('txtEndTime').value = formatDateTimeLocal(now);
            currentFilters.startTime = startTime.toISOString();
            currentFilters.endTime = now.toISOString();
            currentPage = 1;
            loadList();
        });
    });
}

function updateRangeSelection(selected) {
    datePicker.open = false;
    document.querySelectorAll('.btn-quick-date').forEach(button => {
        button.setAttribute('aria-pressed', String(button === selected));
    });
    const custom = !selected && (currentFilters.startTime || currentFilters.endTime);
    datePicker.classList.toggle('selected', Boolean(custom));
    document.getElementById('rangeLabel').textContent = custom ? '自定义' : '时间范围';
    datePicker.querySelector('summary').title = custom
        ? [currentFilters.startTime, currentFilters.endTime].map(t => t ? t.replace('T', ' ') : '不限').join(' 至 ')
        : '自定义时间范围';
}

// 提供最近一小时的输入初值，用户应用后才筛选。
function initDateTimeRange() {
    const now = new Date();
    const oneHourAgo = new Date(now.getTime() - ONE_HOUR_MS);

    document.getElementById('txtStartTime').value = formatDateTimeLocal(oneHourAgo);
    document.getElementById('txtEndTime').value = formatDateTimeLocal(now);
}

// 获取服务器时间并更新日期范围
async function refreshDashboardStatus(updateDateRange) {
    try {
        const response = await dashboardFetch(`${API_BASE}/serverTime`);
        if (!response.ok) return;

        const data = await response.json();
        const serverTime = new Date(data.serverTime);

        if (updateDateRange && !datePicker.open && !currentFilters.startTime && !currentFilters.endTime) {
            const oneHourAgo = new Date(serverTime.getTime() - ONE_HOUR_MS);
            document.getElementById('txtStartTime').value = formatDateTimeLocal(oneHourAgo);
            document.getElementById('txtEndTime').value = formatDateTimeLocal(serverTime);
        }

        updateQueueAlert(data);
    } catch (error) {
        // 获取失败时使用客户端时间，不报错
        console.warn('获取服务器时间失败，使用客户端时间');
    }
}

function updateQueueAlert(status) {
    const alertEl = document.getElementById('queueAlert');
    if (!alertEl) return;

    const droppedCount = Number(status?.droppedCount || 0);
    const queuedCount = Number(status?.queuedCount || 0);

    if (droppedCount <= 0) {
        alertEl.hidden = true;
        alertEl.textContent = '';
        return;
    }

    alertEl.hidden = false;
    alertEl.textContent = `后台日志队列已丢弃 ${droppedCount} 条日志，当前队列中还有 ${queuedCount} 条待处理，请尽快排查写入速度或容量配置。`;
}

// 切换标签
function switchTab(tabName) {
    currentTab = tabName;

    document.querySelectorAll('.tab').forEach(tab => {
        const active = tab.dataset.tab === tabName;
        tab.classList.toggle('active', active);
        tab.setAttribute('aria-selected', String(active));
        tab.tabIndex = active ? 0 : -1;
    });

    // 追踪接口只接受时间范围，隐藏不参与查询的筛选项。
    document.getElementById('logFilters').hidden = tabName !== 'logs';
    document.getElementById('traceCount').hidden = tabName !== 'traces';

    document.querySelectorAll('.panel').forEach(panel => {
        panel.classList.toggle('active', panel.id === `panel${tabName.charAt(0).toUpperCase() + tabName.slice(1)}`);
    });

    loadList();
}

// 执行搜索
function performSearch() {
    let keyword = document.getElementById('searchInput').value.trim();

    // 如果输入不为空且不包含搜索语法（字段= 或 字段 like），则自动包装为 message like 格式
    // 匹配模式：字段名=值 或 字段 like 值（不区分大小写）
    if (keyword && !/^\s*\w+\s*(=|like\s+)/i.test(keyword)) {
        keyword = `message like '${keyword}'`;
    }

    currentFilters.keyword = keyword;
    currentPage = 1;
    loadList();
}

// 连续切换筛选条件时，只展示最后一次请求的结果。
async function loadList() {
    listRequest?.abort();
    listRequest = new AbortController();
    const { signal } = listRequest;
    const isLogs = currentTab === 'logs';
    const list = document.getElementById(isLogs ? 'logList' : 'traceList');
    setRefreshButtonLoading(true);
    document.getElementById('lastUpdated').textContent = '';
    document.getElementById(isLogs ? 'logPagination' : 'traceCount').replaceChildren();
    list.innerHTML = '<div class="empty-state">加载中…</div>';

    try {
        const params = new URLSearchParams();
        if (isLogs) {
            params.set('pageIndex', currentPage);
            params.set('pageSize', DEFAULT_PAGE_SIZE);
            params.set('orderByTimeAscending', 'false');
            if (currentFilters.keyword) params.set('keyword', currentFilters.keyword);
            if (currentFilters.level) params.set('level', currentFilters.level);
        }
        if (currentFilters.startTime) params.set('startTime', new Date(currentFilters.startTime).toISOString());
        if (currentFilters.endTime) params.set('endTime', new Date(currentFilters.endTime).toISOString());

        const response = await dashboardFetch(`${API_BASE}/${currentTab}?${params}`, { signal });
        if (!response.ok) throw new Error(response.status);
        const result = await response.json();
        if (signal.aborted) return;
        list.scrollTop = 0;
        if (isLogs) {
            renderLogList(result);
            renderPagination(result);
        } else {
            renderTraceList(result);
            document.getElementById('traceCount').textContent = `共 ${result.length} 条追踪`;
        }
        document.getElementById('lastUpdated').textContent = '更新于 ' + formatTimestamp(new Date()).slice(11, 19);
    } catch (error) {
        if (signal.aborted) return;
        console.error('加载列表失败', error);
        list.innerHTML = '<div class="empty-state" role="alert">加载失败，请刷新重试</div>';
    } finally {
        if (!signal.aborted) setRefreshButtonLoading(false);
    }
}

function levelName(level) {
    return typeof level === 'number' ? levels[level] || 'Unknown' : String(level);
}

// 列表和追踪弹窗共用相同的时间、级别及消息格式。
function renderLogFields(log) {
    const level = levelName(log.level);
    const timestamp = formatTimestamp(log.timestamp);
    return `
        <span class="log-time"><span>${timestamp.slice(0, 10)}</span> ${timestamp.slice(11)}</span>
        <span class="log-level ${escapeHtml(level.toLowerCase())}">${escapeHtml(level)}</span>
        <span class="log-message">${escapeHtml(log.message)}</span>
    `;
}

function renderLogList(result) {
    const listEl = document.getElementById('logList');
    if (!result.items || result.items.length === 0) {
        listEl.innerHTML = renderEmptyState('没有相关日志', 'M3 7v10a2 2 0 002 2h14a2 2 0 002-2V9a2 2 0 00-2-2h-6l-2-2H5a2 2 0 00-2 2z');
        return;
    }

    const fragment = document.createDocumentFragment();
    result.items.forEach(log => {
        const logItem = document.createElement('div');
        logItem.className = `log-item ${getLogClass(log.level)}`;
        const source = escapeHtml(log.source || log.logger || '—');
        logItem.innerHTML = `
            <button class="log-header" aria-expanded="false">
                ${renderLogFields(log)}
                <span class="log-source" title="${source}">${source}</span>
            </button>
            <div class="log-detail" hidden></div>
        `;

        const header = logItem.querySelector('.log-header');
        const detail = logItem.querySelector('.log-detail');
        header.addEventListener('click', () => {
            const opening = detail.hidden;
            const previous = listEl.querySelector('[aria-expanded="true"]');
            if (previous) {
                previous.setAttribute('aria-expanded', 'false');
                previous.nextElementSibling.hidden = true;
            }

            // 按需构建详情，避免首屏为每条日志创建整张属性表。
            if (opening && !detail.hasChildNodes()) {
                detail.innerHTML = `
                    <table class="property-table">${renderPropertyRows(log)}</table>
                `;
            }
            header.setAttribute('aria-expanded', String(opening));
            detail.hidden = !opening;
        });

        detail.addEventListener('click', event => {
            const button = event.target.closest('[data-search-key]');
            if (button) quickSearch(button.dataset.searchKey, button.closest('tr').querySelector('td').textContent);
        });
        fragment.appendChild(logItem);
    });
    listEl.replaceChildren(fragment);
}

// 渲染属性行
function renderPropertyRows(log) {
    const fields = ['message', 'source', 'timestamp', 'level', 'requestId', 'requestMethod',
        'requestPath', 'responseStatusCode', 'elapsedMilliseconds', 'application', 'environment',
        'appVersion', 'connectionId', 'threadId', 'threadName', 'processId', 'machineName',
        'sdkVersion', 'logger', 'actionId', 'actionName', 'exception'];
    const searchable = ['message', 'source', 'level', 'requestId', 'requestMethod', 'requestPath',
        'application', 'environment', 'logger', 'actionId', 'actionName', 'machineName', 'exception'];

    function row(key, value, canSearch) {
        if (value === undefined || value === null || value === '') return '';
        const text = typeof value === 'object' ? JSON.stringify(value, null, 2) : String(value);
        const name = escapeHtml(key);
        const search = canSearch ? `<button class="prop-status" data-search-key="${name}"
            aria-label="搜索相同的 ${name}" title="搜索相同值">✓</button>` : '';
        const content = key === 'exception' || key === 'stackTrace'
            ? `<pre class="stack-trace">${escapeHtml(text)}</pre>` : escapeHtml(text);
        return `<tr><th scope="row">${search}${name}</th><td>${content}</td></tr>`;
    }

    // 默认异常文本已含堆栈，独立的堆栈只在没有重复时显示。
    if (log.stackTrace && !log.exception?.includes(log.stackTrace)) fields.push('stackTrace');
    const values = { ...log, level: levelName(log.level) };
    return fields.map(key => row(key, values[key], searchable.includes(key))).join('') +
        Object.entries(log.properties || {}).map(([key, value]) => row(key, value, false)).join('');
}

// 快捷搜索
function quickSearch(key, value) {
    document.getElementById('searchInput').value = `${key}="${value}"`;
    performSearch();
}

// 渲染分页
function renderPagination(result) {
    const paginationEl = document.getElementById('logPagination');

    const count = `<span class="page-info">共 <strong>${result.total}</strong> 条日志</span>`;
    if (result.totalPages <= 1) {
        paginationEl.innerHTML = count;
        return;
    }

    const pages = getPageNumbers(currentPage, result.totalPages);
    paginationEl.innerHTML = `
        ${count}
        <button ${!result.hasPrevious ? 'disabled' : ''} onclick="goToPage(${currentPage - 1})">上一页</button>
        ${pages.map(p => {
            if (p === '...') {
                return '<span class="page-ellipsis">...</span>';
            }
            return `<button class="page-number ${p === currentPage ? 'active' : ''}" onclick="goToPage(${p})">${p}</button>`;
        }).join('')}
        <button ${!result.hasNext ? 'disabled' : ''} onclick="goToPage(${currentPage + 1})">下一页</button>
        <span class="mobile-page">${currentPage} / ${result.totalPages}</span>
    `;
}

// 生成分页页码列表
function getPageNumbers(current, total) {
    const delta = 2; // 当前页前后显示的页码数
    const range = [];

    for (let i = Math.max(2, current - delta); i <= Math.min(total - 1, current + delta); i++) {
        range.push(i);
    }

    const result = [];

    if (current - delta > 2) {
        result.push(1, '...');
    } else {
        result.push(1);
    }

    range.forEach(p => result.push(p));

    if (current + delta < total - 1) {
        result.push('...', total);
    } else {
        result.push(total);
    }

    return result;
}

// 翻页
function goToPage(page) {
    currentPage = page;
    loadList();
}

// 渲染追踪列表
function renderTraceList(traces) {
    const listEl = document.getElementById('traceList');

    if (!traces || traces.length === 0) {
        listEl.innerHTML = renderEmptyState('没有追踪记录', 'M13 10V3L4 14h7v7l9-11h-7z');
        return;
    }

    listEl.innerHTML = `
        <table class="trace-table">
            <thead>
                <tr>
                    <th>请求 ID</th><th>请求</th><th>状态</th><th>耗时</th>
                    <th>日志数</th><th>开始时间</th><th>结束时间</th>
                </tr>
            </thead>
            <tbody>
                ${traces.map(trace => `
                    <tr class="${trace.hasError ? 'trace-row-has-error' : ''}">
                        <td class="trace-id"><button title="查看追踪详情">${escapeHtml(trace.requestId)}</button></td>
                        <td class="trace-path"><b>${escapeHtml(trace.requestMethod || '')}</b> ${escapeHtml(trace.requestPath || '—')}</td>
                        <td class="trace-status"><span class="${getStatusCodeClass(trace.responseStatusCode)}">${trace.responseStatusCode || '—'}</span></td>
                        <td class="trace-duration">${trace.duration.toFixed(0)} ms</td>
                        <td class="trace-count">${trace.logCount}</td>
                        <td class="trace-start">${formatTimestamp(trace.firstTimestamp)}</td>
                        <td class="trace-end">${formatTimestamp(trace.lastTimestamp)}</td>
                    </tr>
                `).join('')}
            </tbody>
        </table>
    `;
    listEl.querySelectorAll('tbody tr').forEach((row, index) => {
        row.addEventListener('click', () => viewTraceDetail(traces[index].requestId));
    });
}

// 根据状态码获取 CSS 类
function getStatusCodeClass(statusCode) {
    if (!statusCode) return '';
    if (statusCode >= 200 && statusCode < 300) return 'status-success';
    if (statusCode >= 300 && statusCode < 400) return 'status-redirect';
    if (statusCode >= 400 && statusCode < 500) return 'status-client-error';
    if (statusCode >= 500) return 'status-server-error';
    return '';
}

// 查看追踪详情
async function viewTraceDetail(requestId) {
    try {
        const response = await dashboardFetch(`${API_BASE}/traces/${encodeURIComponent(requestId)}`);
        if (!response.ok) return;
        const logs = await response.json();

        // 在弹窗中显示追踪详情
        showTraceModal(requestId, logs);
    } catch (error) {
        console.error('加载追踪详情失败:', error);
    }
}

// 显示追踪详情弹窗
function showTraceModal(requestId, logs) {
    const body = document.getElementById('logDetailBody');
    document.getElementById('modalTitle').textContent = `追踪详情 · ${requestId}`;
    body.innerHTML = `
        <div class="trace-summary">共 ${logs.length} 条日志</div>
        ${logs.map(log => `
            <div class="log-item ${getLogClass(log.level)}">
                <div class="log-header">${renderLogFields(log)}</div>
            </div>
        `).join('')}
    `;
    modal.showModal();
    body.scrollTop = 0;
}

// 工具函数

// 渲染空状态
function renderEmptyState(message, svgPath) {
    return `
        <div class="empty-state">
            <svg class="empty-icon" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                <path d="${svgPath}"/>
            </svg>
            <p>${escapeHtml(message)}</p>
        </div>
    `;
}

// 设置刷新按钮加载状态
function setRefreshButtonLoading(loading) {
    const btn = document.getElementById('btnRefresh');
    btn.classList.toggle('loading', loading);
    btn.disabled = loading;
}

function getLogClass(level) {
    const levelLower = levelName(level).toLowerCase();
    if (levelLower === 'error' || levelLower === 'fatal' || levelLower === 'critical') return 'error';
    if (levelLower === 'warn' || levelLower === 'warning') return 'warn';
    return '';
}

function formatTimestamp(timestamp) {
    const date = new Date(timestamp);
    return `${date.getFullYear().toString().padStart(4, '0')}-${(date.getMonth() + 1).toString().padStart(2, '0')}-${date.getDate().toString().padStart(2, '0')} ${date.getHours().toString().padStart(2, '0')}:${date.getMinutes().toString().padStart(2, '0')}:${date.getSeconds().toString().padStart(2, '0')}.${date.getMilliseconds().toString().padStart(3, '0')}`;
}

function formatDateTimeLocal(date) {
    return `${date.getFullYear().toString().padStart(4, '0')}-${(date.getMonth() + 1).toString().padStart(2, '0')}-${date.getDate().toString().padStart(2, '0')}T${date.getHours().toString().padStart(2, '0')}:${date.getMinutes().toString().padStart(2, '0')}`;
}

function escapeHtml(str) {
    if (!str) return '';
    return String(str)
        .replace(/&/g, '&amp;')
        .replace(/</g, '&lt;')
        .replace(/>/g, '&gt;')
        .replace(/"/g, '&quot;')
        .replace(/'/g, '&#39;');
}
