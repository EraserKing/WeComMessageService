(function () {
  'use strict';

  var STORAGE_BASE = 'todo.baseUrl';
  var STORAGE_KEY = 'todo.apiKey';
  var WEEKDAYS = [
    { value: 'mon', label: '一' },
    { value: 'tue', label: '二' },
    { value: 'wed', label: '三' },
    { value: 'thu', label: '四' },
    { value: 'fri', label: '五' },
    { value: 'sat', label: '六' },
    { value: 'sun', label: '日' }
  ];
  var WEEKDAY_CN = { mon: '一', tue: '二', wed: '三', thu: '四', fri: '五', sat: '六', sun: '日' };
  var KIND_LABEL = { once: '一次', several: '多次', recurring: '重复' };
  var MAX_RULES = 4;
  var BUILD = '2026-10-24.5';

  var el = {
    connect: document.getElementById('connect'),
    connectForm: document.getElementById('connectForm'),
    connectError: document.getElementById('connectError'),
    connectButton: document.getElementById('connectButton'),
    baseInput: document.getElementById('baseInput'),
    keyInput: document.getElementById('keyInput'),

    app: document.getElementById('app'),
    statusLine: document.getElementById('statusLine'),
    list: document.getElementById('list'),
    empty: document.getElementById('empty'),
    newButton: document.getElementById('newButton'),
    emptyNew: document.getElementById('emptyNew'),
    settingsButton: document.getElementById('settingsButton'),

    editor: document.getElementById('editor'),
    editorForm: document.getElementById('editorForm'),
    editorTitle: document.getElementById('editorTitle'),
    editorError: document.getElementById('editorError'),
    nameInput: document.getElementById('nameInput'),
    categoryInput: document.getElementById('categoryInput'),
    kindTabs: document.getElementById('kindTabs'),
    oncePane: document.getElementById('oncePane'),
    onceDate: document.getElementById('onceDate'),
    severalPane: document.getElementById('severalPane'),
    dateRows: document.getElementById('dateRows'),
    addDate: document.getElementById('addDate'),
    recurringPane: document.getElementById('recurringPane'),
    ruleChips: document.getElementById('ruleChips'),
    ruleType: document.getElementById('ruleType'),
    weeklyParams: document.getElementById('weeklyParams'),
    monthlyDay: document.getElementById('monthlyDay'),
    yearlyParams: document.getElementById('yearlyParams'),
    yearlyMonth: document.getElementById('yearlyMonth'),
    yearlyDay: document.getElementById('yearlyDay'),
    addRule: document.getElementById('addRule'),
    leadInput: document.getElementById('leadInput'),
    cancelEdit: document.getElementById('cancelEdit'),

    completeDialog: document.getElementById('completeDialog'),
    completeForm: document.getElementById('completeForm'),
    completeText: document.getElementById('completeText'),
    completeDates: document.getElementById('completeDates'),
    completeError: document.getElementById('completeError'),
    cancelComplete: document.getElementById('cancelComplete'),

    toast: document.getElementById('toast'),
    buildLine: document.getElementById('buildLine')
  };

  var state = {
    baseUrl: '',
    key: '',
    items: [],
    editing: null,
    completing: null,
    toastTimer: null
  };

  /* ---------------- helpers ---------------- */

  // Resolving the path against the base is the only join that cannot go wrong: a trailing slash,
  // a path such as /pages/todo or a port on the base are all handled by the browser, so
  // "https://host" + "api/todo" can never become "https://hostapi/todo" again.
  function apiUrl(path) {
    return new URL(path, state.baseUrl).href;
  }

  function normalizeBase(value) {
    var base = (value || '').trim();
    if (!base) {
      throw new Error('请填写 Base URL。');
    }
    if (!/^https?:\/\//i.test(base)) {
      base = 'http://' + base;
    }
    try {
      new URL(base);
    } catch {
      throw new Error('Base URL 格式不正确。');
    }
    return base;
  }

  function fmtDate(ymd) {
    if (!ymd) {
      return '';
    }
    var parts = ymd.split('-');
    return Number(parts[1]) + '/' + Number(parts[2]);
  }

  function fmtFullDate(ymd) {
    if (!ymd) {
      return '';
    }
    var parts = ymd.split('-');
    return parts[0] + '/' + Number(parts[1]) + '/' + Number(parts[2]);
  }

  function todayString() {
    var now = new Date();
    var month = String(now.getMonth() + 1).padStart(2, '0');
    var day = String(now.getDate()).padStart(2, '0');
    return now.getFullYear() + '-' + month + '-' + day;
  }

  function ruleLabel(rules) {
    var weekly = [];
    var others = [];
    (rules || []).forEach(function (rule) {
      var parts = String(rule).split(':');
      if (parts[0] === 'weekly' && WEEKDAY_CN[parts[1]]) {
        weekly.push(WEEKDAY_CN[parts[1]]);
      } else if (parts[0] === 'monthly') {
        others.push('每月' + parts[1]);
      } else if (parts[0] === 'yearly') {
        others.push('每年' + parts[1]);
      }
    });

    var labels = [];
    if (weekly.length) {
      labels.push('每周' + weekly.join('/'));
    }
    return labels.concat(others).join('、');
  }

  function toast(message, kind) {
    el.toast.textContent = message;
    el.toast.className = 'toast' + (kind === 'err' ? ' err' : '');
    el.toast.hidden = false;
    clearTimeout(state.toastTimer);
    state.toastTimer = setTimeout(function () {
      el.toast.hidden = true;
    }, 3200);
  }

  function showError(node, message) {
    if (!message) {
      node.hidden = true;
      node.textContent = '';
      return;
    }
    node.textContent = message;
    node.hidden = false;
  }

  /* ---------------- api ---------------- */

  function api(path, options) {
    var opts = options || {};
    var headers = { 'X-API-Key': state.key };
    var init = { method: opts.method || 'GET', headers: headers };

    if (opts.body !== undefined) {
      headers['Content-Type'] = 'application/json';
      init.body = JSON.stringify(opts.body);
    }

    return fetch(apiUrl(path), init).then(function (response) {
      return response.text().then(function (text) {
        var payload = null;
        if (text) {
          try {
            payload = JSON.parse(text);
          } catch {
            payload = null;
          }
        }

        if (!response.ok) {
          var message = (payload && payload.message) || ('服务返回 ' + response.status);
          var error = new Error(message);
          error.status = response.status;
          throw error;
        }

        return payload;
      });
    });
  }

  /* ---------------- connect ---------------- */

  function showConnect(message) {
    el.app.hidden = true;
    el.connect.hidden = false;
    el.baseInput.value = state.baseUrl || defaultBase();
    el.keyInput.value = state.key || '';
    showError(el.connectError, message || '');
  }

  function defaultBase() {
    var origin = window.location.origin;
    return origin && origin.indexOf('http') === 0 ? origin : '';
  }

  async function connect(base, key, quiet) {
    try {
      state.baseUrl = normalizeBase(base || defaultBase());
    } catch (error) {
      showConnect(error.message);
      return;
    }

    state.key = (key || '').trim();

    if (!state.key) {
      showConnect('请填写 API Key。');
      return;
    }

    el.connectButton.disabled = true;
    showError(el.connectError, '');

    try {
      var data = await api('/api/todo');
      state.items = (data && data.items) || [];
      localStorage.setItem(STORAGE_BASE, state.baseUrl);
      localStorage.setItem(STORAGE_KEY, state.key);
      el.connect.hidden = true;
      el.app.hidden = false;
      render();
      if (!quiet) {
        toast('已连接');
      }
    } catch (error) {
      if (error.status === 401) {
        showConnect('API Key 无效。');
      } else if (error.status) {
        showConnect(error.message);
      } else {
        // The url is shown on purpose: a proxy that rewrites or a policy that blocks the request
        // is impossible to tell apart otherwise.
        showConnect('无法连接 ' + apiUrl('/api/todo') + '（' + (error.message || '网络错误') +
          '）。请检查地址、证书，以及代理是否允许该地址。');
      }
    } finally {
      el.connectButton.disabled = false;
    }
  }

  /* ---------------- list ---------------- */

  async function refresh(quiet) {
    try {
      var data = await api('/api/todo');
      state.items = (data && data.items) || [];
      render();
    } catch (error) {
      if (error.status === 401) {
        showConnect('API Key 已失效，请重新连接。');
        return;
      }
      if (!quiet) {
        toast(error.message || '刷新失败', 'err');
      }
    }
  }

  function render() {
    var total = state.items.length;
    var today = todayString();
    var next = null;
    state.items.forEach(function (item) {
      if (item.next_date && (!next || item.next_date < next)) {
        next = item.next_date;
      }
    });

    el.statusLine.textContent = total === 0
      ? '没有待办事项。'
      : '共 ' + total + ' 项' + (next ? ' · 最近 ' + fmtFullDate(next) : '') +
        (next && next < today ? ' · 有已过期的项' : '');

    el.list.textContent = '';
    state.items.forEach(function (item) {
      el.list.appendChild(renderRow(item, today));
    });

    el.empty.hidden = total !== 0;
  }

  function renderRow(item, today) {
    var li = document.createElement('li');
    li.className = 'row';

    var main = document.createElement('div');
    main.className = 'row-main';

    var title = document.createElement('div');
    title.className = 'row-title';

    var badge = document.createElement('span');
    badge.className = 'badge ' + item.kind;
    badge.textContent = KIND_LABEL[item.kind] || item.kind;
    title.appendChild(badge);

    var name = document.createElement('span');
    name.className = 'row-name';
    name.textContent = item.name;
    title.appendChild(name);

    main.appendChild(title);

    var meta = document.createElement('div');
    meta.className = 'row-meta';

    var when = document.createElement('span');
    if (item.kind === 'recurring') {
      when.textContent = ruleLabel(item.repeat);
    } else {
      when.textContent = fmtDate(item.next_date);
      if (item.dates && item.dates.length > 1) {
        when.textContent += ' · 共 ' + item.dates.length + ' 个日期';
      }
    }
    if (item.next_date && item.next_date < today && item.kind !== 'recurring') {
      when.className = 'expired';
      when.textContent += ' · 已过期';
    }
    meta.appendChild(when);

    if (item.category) {
      var category = document.createElement('span');
      category.textContent = item.category;
      meta.appendChild(category);
    }

    if (item.lead_days > 0) {
      var lead = document.createElement('span');
      lead.textContent = '提前 ' + item.lead_days + ' 天';
      meta.appendChild(lead);
    }

    main.appendChild(meta);

    var actions = document.createElement('div');
    actions.className = 'row-actions';

    if (item.kind !== 'recurring') {
      var done = document.createElement('button');
      done.type = 'button';
      done.className = 'icon-button done';
      done.textContent = '完成';
      done.addEventListener('click', function () {
        openComplete(item);
      });
      actions.appendChild(done);
    }

    var edit = document.createElement('button');
    edit.type = 'button';
    edit.className = 'icon-button';
    edit.textContent = '编辑';
    edit.addEventListener('click', function () {
      openEditor(item);
    });
    actions.appendChild(edit);

    var remove = document.createElement('button');
    remove.type = 'button';
    remove.className = 'icon-button danger';
    remove.textContent = '删除';
    remove.addEventListener('click', function () {
      removeItem(item);
    });
    actions.appendChild(remove);

    li.appendChild(main);
    li.appendChild(actions);
    return li;
  }

  async function removeItem(item) {
    if (!window.confirm('删除「' + item.name + '」？')) {
      return;
    }

    try {
      await api('/api/todo/' + encodeURIComponent(item.id), { method: 'DELETE' });
      await refresh(true);
      toast('已删除');
    } catch (error) {
      toast(error.message || '删除失败', 'err');
    }
  }

  /* ---------------- editor ---------------- */

  function openEditor(item) {
    state.editing = {
      id: item ? item.id : null,
      kind: item ? item.kind : 'once',
      dates: item && item.kind !== 'recurring' && Array.isArray(item.dates) ? item.dates.slice() : [],
      rules: item && Array.isArray(item.repeat) ? item.repeat.slice() : []
    };

    el.editorTitle.textContent = item ? '编辑待办' : '新建待办';
    el.nameInput.value = item ? item.name : '';
    el.categoryInput.value = item ? item.category : '';
    el.leadInput.value = item ? item.lead_days : 0;
    el.onceDate.value = state.editing.kind === 'once' && state.editing.dates.length
      ? state.editing.dates[0]
      : todayString();

    if (state.editing.kind === 'several' && state.editing.dates.length === 0) {
      state.editing.dates.push(todayString());
    }

    showError(el.editorError, '');
    selectKind(state.editing.kind);
    renderDateRows();
    renderRuleChips();
    el.editor.showModal();
    el.nameInput.focus();
  }

  function selectKind(kind) {
    state.editing.kind = kind;

    Array.prototype.forEach.call(el.kindTabs.querySelectorAll('.tab'), function (tab) {
      tab.setAttribute('aria-selected', String(tab.dataset.kind === kind));
    });

    el.oncePane.hidden = kind !== 'once';
    el.severalPane.hidden = kind !== 'several';
    el.recurringPane.hidden = kind !== 'recurring';
  }

  function renderDateRows() {
    el.dateRows.textContent = '';

    state.editing.dates.forEach(function (date, index) {
      var row = document.createElement('div');
      row.className = 'date-row';

      var input = document.createElement('input');
      input.type = 'date';
      input.value = date;
      input.addEventListener('change', function () {
        state.editing.dates[index] = input.value;
      });
      row.appendChild(input);

      var remove = document.createElement('button');
      remove.type = 'button';
      remove.className = 'icon-button danger';
      remove.textContent = '移除';
      remove.addEventListener('click', function () {
        state.editing.dates.splice(index, 1);
        if (state.editing.dates.length === 0) {
          state.editing.dates.push(todayString());
        }
        renderDateRows();
      });
      row.appendChild(remove);

      el.dateRows.appendChild(row);
    });
  }

  function renderRuleChips() {
    el.ruleChips.textContent = '';

    state.editing.rules.forEach(function (rule, index) {
      var chip = document.createElement('span');
      chip.className = 'chip';

      var label = document.createElement('span');
      var parts = rule.split(':');
      if (parts[0] === 'weekly') {
        label.textContent = '每周' + (WEEKDAY_CN[parts[1]] || parts[1]);
      } else if (parts[0] === 'monthly') {
        label.textContent = '每月' + parts[1];
      } else {
        label.textContent = '每年' + parts[1];
      }
      chip.appendChild(label);

      var remove = document.createElement('button');
      remove.type = 'button';
      remove.setAttribute('aria-label', '移除规则');
      remove.textContent = '×';
      remove.addEventListener('click', function () {
        state.editing.rules.splice(index, 1);
        renderRuleChips();
      });
      chip.appendChild(remove);

      el.ruleChips.appendChild(chip);
    });
  }

  function addRules() {
    var kind = el.ruleType.value;
    var created = [];

    if (kind === 'weekly') {
      Array.prototype.forEach.call(el.weeklyParams.querySelectorAll('input:checked'), function (input) {
        created.push('weekly:' + input.value);
      });
      if (created.length === 0) {
        showError(el.editorError, '请至少选择一天。');
        return;
      }
    } else if (kind === 'monthly') {
      var day = Number(el.monthlyDay.value);
      if (!Number.isInteger(day) || day < 1 || day > 31) {
        showError(el.editorError, '每月日期需要在 1 到 31 之间。');
        return;
      }
      created.push('monthly:' + day);
    } else {
      var month = Number(el.yearlyMonth.value);
      var yearDay = Number(el.yearlyDay.value);
      if (!Number.isInteger(yearDay) || yearDay < 1 || yearDay > 31) {
        showError(el.editorError, '日期需要在 1 到 31 之间。');
        return;
      }
      created.push('yearly:' + month + '-' + String(yearDay).padStart(2, '0'));
    }

    var added = 0;
    created.forEach(function (rule) {
      if (state.editing.rules.indexOf(rule) === -1 && state.editing.rules.length < MAX_RULES) {
        state.editing.rules.push(rule);
        added++;
      }
    });

    if (added === 0) {
      showError(el.editorError, '规则已存在，或已达到 ' + MAX_RULES + ' 条上限。');
      return;
    }

    showError(el.editorError, '');
    renderRuleChips();
  }

  function collectEditor() {
    var name = el.nameInput.value.trim();
    if (!name) {
      throw new Error('请填写名称。');
    }

    var payload = {
      name: name,
      category: el.categoryInput.value.trim(),
      dates: [],
      repeat: [],
      lead_days: Math.min(365, Math.max(0, Number(el.leadInput.value) || 0))
    };

    if (state.editing.kind === 'once') {
      if (!el.onceDate.value) {
        throw new Error('请选择日期。');
      }
      payload.dates = [el.onceDate.value];
    } else if (state.editing.kind === 'several') {
      var dates = state.editing.dates.filter(function (date) {
        return !!date;
      });
      if (dates.length === 0) {
        throw new Error('请至少添加一个日期。');
      }
      payload.dates = dates;
    } else {
      if (state.editing.rules.length === 0) {
        throw new Error('请至少添加一条重复规则。');
      }
      payload.repeat = state.editing.rules.slice();
    }

    return payload;
  }

  async function saveEditor(event) {
    event.preventDefault();

    var payload;
    try {
      payload = collectEditor();
    } catch (error) {
      showError(el.editorError, error.message);
      return;
    }

    try {
      if (state.editing.id) {
        await api('/api/todo/' + encodeURIComponent(state.editing.id), { method: 'PUT', body: payload });
      } else {
        await api('/api/todo', { method: 'POST', body: payload });
      }

      el.editor.close();
      await refresh(true);
      toast('已保存');
    } catch (error) {
      showError(el.editorError, error.message || '保存失败');
    }
  }

  /* ---------------- complete ---------------- */

  function openComplete(item) {
    state.completing = item;
    showError(el.completeError, '');
    el.completeDates.textContent = '';

    if (item.kind === 'several') {
      el.completeText.textContent = '「' + item.name + '」有 ' + item.dates.length + ' 个日期，完成哪一个？';

      item.dates.forEach(function (date, index) {
        var row = document.createElement('label');
        row.className = 'date-row';

        var radio = document.createElement('input');
        radio.type = 'radio';
        radio.name = 'completeDate';
        radio.value = date;
        radio.checked = index === 0;

        var text = document.createElement('span');
        text.textContent = fmtFullDate(date);

        row.appendChild(radio);
        row.appendChild(text);
        el.completeDates.appendChild(row);
      });
    } else {
      el.completeText.textContent = '确定完成「' + item.name + '」（' + fmtFullDate(item.dates[0]) + '）？';
    }

    el.completeDialog.showModal();
  }

  async function confirmComplete(event) {
    event.preventDefault();

    var item = state.completing;
    if (!item) {
      return;
    }

    var date;
    if (item.kind === 'several') {
      var checked = el.completeDates.querySelector('input[name="completeDate"]:checked');
      if (!checked) {
        showError(el.completeError, '请选择一个日期。');
        return;
      }
      date = checked.value;
    } else {
      date = item.dates[0];
    }

    try {
      var result = await api('/api/todo/' + encodeURIComponent(item.id) + '/complete', {
        method: 'POST',
        body: { date: date }
      });

      el.completeDialog.close();
      await refresh(true);
      toast(result && result.message === 'completed, item deleted' ? '已完成，该项已删除' : '已完成');
    } catch (error) {
      showError(el.completeError, error.message || '完成失败');
    }
  }

  /* ---------------- events ---------------- */

  el.connectForm.addEventListener('submit', function (event) {
    event.preventDefault();
    connect(el.baseInput.value, el.keyInput.value, false);
  });

  el.settingsButton.addEventListener('click', function () {
    showConnect('');
  });

  el.newButton.addEventListener('click', function () {
    openEditor(null);
  });

  el.emptyNew.addEventListener('click', function () {
    openEditor(null);
  });

  el.kindTabs.addEventListener('click', function (event) {
    var tab = event.target.closest('.tab');
    if (!tab) {
      return;
    }

    selectKind(tab.dataset.kind);

    if (tab.dataset.kind === 'several' && state.editing.dates.length === 0) {
      state.editing.dates.push(el.onceDate.value || todayString());
      renderDateRows();
    }
  });

  el.addDate.addEventListener('click', function () {
    state.editing.dates.push(todayString());
    renderDateRows();
  });

  el.ruleType.addEventListener('change', function () {
    var kind = el.ruleType.value;
    el.weeklyParams.hidden = kind !== 'weekly';
    el.monthlyDay.hidden = kind !== 'monthly';
    el.yearlyParams.hidden = kind !== 'yearly';
  });

  el.addRule.addEventListener('click', addRules);
  el.editorForm.addEventListener('submit', saveEditor);
  el.cancelEdit.addEventListener('click', function () {
    el.editor.close();
  });

  el.completeForm.addEventListener('submit', confirmComplete);
  el.cancelComplete.addEventListener('click', function () {
    el.completeDialog.close();
  });

  /* ---------------- boot ---------------- */

  WEEKDAYS.forEach(function (weekday) {
    var label = document.createElement('label');
    var input = document.createElement('input');
    input.type = 'checkbox';
    input.value = weekday.value;
    label.appendChild(input);
    label.appendChild(document.createTextNode(weekday.label));
    el.weeklyParams.appendChild(label);
  });

  for (var month = 1; month <= 12; month++) {
    var option = document.createElement('option');
    option.value = String(month);
    option.textContent = month + ' 月';
    el.yearlyMonth.appendChild(option);
  }

  el.buildLine.textContent = 'app.js ' + BUILD;
  console.info('[todo] build ' + BUILD);

  (function boot() {
    var savedBase = localStorage.getItem(STORAGE_BASE) || '';
    var savedKey = localStorage.getItem(STORAGE_KEY) || '';

    if (savedBase && savedKey) {
      connect(savedBase, savedKey, true);
    } else {
      showConnect('');
    }
  })();
})();
