(function () {
  'use strict';

  var els = {
    sub: document.getElementById('sub'),
    status: document.getElementById('status'),
    spinner: document.getElementById('spinner'),
    icon: document.getElementById('icon'),
    title: document.getElementById('status-title'),
    detail: document.getElementById('status-detail'),
    actions: document.getElementById('actions'),
    retry: document.getElementById('retry'),
    edit: document.getElementById('edit'),
    form: document.getElementById('form'),
    episode: document.getElementById('episodeInput'),
    key: document.getElementById('keyInput')
  };

  // Some clients keep the href's entities instead of decoding them, so "&amp;key=" has to work
  // as well as "&key=".
  var params = new URLSearchParams(window.location.search.replace(/&amp;/g, '&'));
  var state = {
    episodeId: (params.get('episodeId') || '').trim(),
    key: (params.get('key') || '').trim()
  };

  // The key arrives in the query string so this page can act on its own. Take it out of sight
  // as soon as it has been read.
  if (params.has('key')) {
    params.delete('key');
    var query = params.toString();
    window.history.replaceState(null, '', window.location.pathname + (query ? '?' + query : '') + window.location.hash);
  }

  function showLoading() {
    els.status.className = 'status';
    els.status.hidden = false;
    els.spinner.hidden = false;
    els.icon.hidden = true;
    els.title.textContent = '正在添加到 qBittorrent…';
    els.detail.textContent = '';
    els.actions.hidden = true;
    els.form.hidden = true;
  }

  function showResult(kind, title, detail) {
    els.status.className = 'status ' + kind;
    els.status.hidden = false;
    els.spinner.hidden = true;
    els.icon.hidden = false;
    els.icon.textContent = kind === 'ok' ? '✓' : '!';
    els.title.textContent = title;
    els.detail.textContent = detail || '';
    els.form.hidden = true;
    els.actions.hidden = kind === 'ok';
    els.retry.hidden = kind === 'ok';
  }

  function showForm() {
    els.form.hidden = false;
    els.status.hidden = true;
    els.actions.hidden = true;
    els.sub.textContent = '手工输入 Episode ID 和 API Key';
    els.episode.value = state.episodeId;
    els.key.value = state.key;
    if (!state.episodeId) {
      els.episode.focus();
    } else {
      els.key.focus();
    }
  }

  function describeStatus(code) {
    switch (code) {
      case 400:
        return 'Episode ID 不合法。';
      case 401:
        return 'API Key 无效。';
      case 404:
        return '找不到这一集。';
      case 502:
        return 'qBittorrent 没有响应。';
      default:
        return '服务器返回了 ' + code + '。';
    }
  }

  async function submit() {
    if (!state.episodeId || !state.key) {
      showForm();
      return;
    }

    showLoading();
    els.sub.textContent = 'Episode ' + state.episodeId;

    var response;
    try {
      response = await fetch('/api/mikan/addEpisode', {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          'X-API-Key': state.key
        },
        body: JSON.stringify({ episodeId: state.episodeId })
      });
    } catch {
      showResult('err', '无法连接服务器', '请确认网络可用，以及服务是否正在运行。');
      return;
    }

    var payload = null;
    try {
      payload = await response.json();
    } catch {
      payload = null;
    }

    if (response.ok && payload && payload.success) {
      showResult('ok', '已添加到 qBittorrent', payload.title || '');
      return;
    }

    if (response.status === 401) {
      showResult('err', 'API Key 无效', '链接里的 Key 可能已经轮换，请用最新的通知重新打开。');
      return;
    }

    showResult('err', '添加失败', (payload && payload.message) || describeStatus(response.status));
  }

  els.form.addEventListener('submit', function (event) {
    event.preventDefault();
    state.episodeId = els.episode.value.trim();
    state.key = els.key.value.trim();
    submit();
  });

  els.retry.addEventListener('click', submit);

  els.edit.addEventListener('click', showForm);

  if (state.episodeId && state.key) {
    submit();
  } else {
    showForm();
  }
})();
