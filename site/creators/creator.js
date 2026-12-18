const field = document.querySelector('#fp');
const clean = value => value.replace(/[\s:-]/g, '').toLowerCase();
field.addEventListener('input', () => field.setCustomValidity(''));
field.form.addEventListener('submit', event => {
  event.preventDefault();
  const fp = clean(field.value);
  if (!/^[a-f0-9]{64}$/.test(fp)) {
    field.setCustomValidity('Copy the full 64-character signing key fingerprint from the importer.');
    field.reportValidity();
    return;
  }
  location.assign('https://rycia-creators.ryciasoulblight.workers.dev/keys/' + fp);
});
