const compatibility = document.querySelector('#compatibility');
const search = document.querySelector('#search');
const statusMessage = document.querySelector('#status');
const feeds = document.querySelector('#feeds');
const packages = document.querySelector('#packages');

function element(tag, text) {
  const node = document.createElement(tag);
  node.textContent = text;
  return node;
}

function link(path, label) {
  const anchor = element('a', label);
  anchor.href = path;
  return anchor;
}

function feedRow(feed) {
  const row = document.createElement('div');
  row.className = 'feed';
  row.dataset.channel = feed.channel;
  const url = link(feed.url, feed.url);
  const copy = element('button', 'Copy URL');
  copy.setAttribute('aria-label', 'Copy ' + feed.channel + ' feed URL');
  copy.onclick = async () => {
    try {
      await navigator.clipboard.writeText(url.href);
      copy.textContent = 'Copied!';
      setTimeout(() => { copy.textContent = 'Copy URL'; }, 1800);
    } catch {
      window.prompt('Copy this feed URL', url.href);
    }
  };
  const count = feed.packages.length;
  row.append(element('strong', feed.channel), url,
    element('small', count + (count === 1 ? ' package' : ' packages')), copy);
  return row;
}

function renderPackages(selected) {
  const query = search.value.trim().toLowerCase();
  packages.replaceChildren();
  for (const feed of selected) {
    for (const pkg of feed.packages) {
      const fields = [pkg.id, pkg.name, pkg.author, pkg.category, pkg.description, feed.channel];
      if (!fields.join(' ').toLowerCase().includes(query)) continue;
      const article = document.createElement('article');
      const metadata = [pkg.author, pkg.category, feed.channel, feed.platform].filter(Boolean);
      article.append(element('h3', pkg.name || pkg.id),
        element('small', metadata.join(' · ')),
        element('p', pkg.description),
        link(pkg.downloadUrl, 'Download v' + pkg.version + ' (.mpack)'));
      if (pkg.sha256) {
        const details = element('details', '');
        details.append(element('summary', 'SHA-256 checksum'), element('code', pkg.sha256));
        article.append(details);
      }
      packages.append(article);
    }
  }
  if (!packages.childElementCount) {
    packages.append(element('p', query ? 'No packages match your search.' :
      'No packages have been published for IDE compatibility ' + compatibility.value + ' yet.'));
  }
}

async function loadCatalog() {
  const response = await fetch('catalog.json');
  if (!response.ok) throw new Error('Catalog request failed: ' + response.status);
  const catalog = await response.json();
  const versions = [...new Set(catalog.feeds.map(feed => feed.compatibility))];
  if (!versions.length) throw new Error('Missing compatibility versions');
  versions.sort((a, b) => b.localeCompare(a, 'en', { numeric: true }));
  for (const version of versions) compatibility.add(new Option(version, version));

  compatibility.onchange = () => {
    const selected = catalog.feeds.filter(feed => feed.compatibility === compatibility.value);
    feeds.replaceChildren(...selected.map(feedRow));
    search.disabled = selected.every(feed => !feed.packages.length);
    search.value = '';
    search.oninput = () => renderPackages(selected);
    renderPackages(selected);
  };
  compatibility.onchange();
  statusMessage.hidden = true;
  document.querySelector('#store').hidden = false;
}

loadCatalog().catch(error => {
  console.error(error);
  statusMessage.textContent = 'Could not load the catalog. Refresh the page to try again.';
});
