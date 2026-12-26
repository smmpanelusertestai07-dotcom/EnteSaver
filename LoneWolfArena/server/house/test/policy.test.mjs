// What the agent's role may do at AWS (../agent_policy.json), asked with a small copy of AWS's own rules for a policy:
// a deny wins, then an allow, and what neither names is refused. AWS itself is not asked here. (Before a change of the
// file: every action and condition by its name against servicereference.us-east-1.amazonaws.com, AWS's own list.)
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';

const TEXT = readFileSync(new URL('../agent_policy.json', import.meta.url), 'utf8');
const { Version, Statement } = JSON.parse(TEXT);
const list = (x) => (Array.isArray(x) ? x : [x]);
const fits = (form, text, flags = '') => new RegExp(`^${form.replace(/[.+?^${}()|[\]\\]/g, '\\$&').replaceAll('*', '.*')}$`, flags).test(text);
const RULES = {
  StringEquals: (x, v) => x !== undefined && v.includes(x),
  StringNotEquals: (x, v) => x === undefined || !v.includes(x),
  NumericGreaterThan: (x, v) => x !== undefined && Number(x) > Number(v[0]),
  NumericLessThanEquals: (x, v) => x !== undefined && Number(x) <= Number(v[0]),
  Bool: (x, v) => x !== undefined && x === v[0],
  Null: (x, v) => (x === undefined) === (v[0] === 'true'),
};
/** 'yes', 'no' (nothing allows it) or 'DENY <which one>'. The words of an ask do not care about large and small letters. */
function may(action, resource = '*', keys = {}) {
  const k = Object.fromEntries(Object.entries({ 'aws:RequestedRegion': 'ap-south-1', ...keys }).map(([a, b]) => [a.toLowerCase(), b]));
  let said = 'no';
  for (const s of Statement) {
    if (s.Action ? !list(s.Action).some((a) => fits(a, action, 'i')) : list(s.NotAction).some((a) => fits(a, action, 'i'))) continue;
    if (!list(s.Resource).some((r) => fits(r, resource))) continue;
    const holds = Object.entries(s.Condition ?? {}).every(([rule, c]) => Object.entries(c).every(([key, v]) => {
      assert.ok(RULES[rule], `this test does not know ${rule}`);
      return RULES[rule](k[key.toLowerCase()], list(v).map(String));
    }));
    if (!holds) continue;
    if (s.Effect === 'Deny') return `DENY ${s.Sid}`;
    said = 'yes';
  }
  return said;
}
const E = 'arn:aws:ec2:ap-south-1:1:';
const UBUNTU = 'arn:aws:ec2:ap-south-1::image/ami-1';
const NEW = { 'aws:RequestTag/wolf-house': 'a1', 'aws:RequestTag/wolf-house-hours': '6', 'ec2:MetadataHttpTokens': 'required' };
const DISK = { 'aws:RequestTag/wolf-house': 'a1', 'ec2:VolumeSize': '10', 'ec2:VolumeType': 'gp3', 'ec2:Encrypted': 'true' };
const OURS = { 'aws:ResourceTag/wolf-house': 'a1' };
const EC2 = { 'kms:ViaService': 'ec2.ap-south-1.amazonaws.com' };
const KEY = 'arn:aws:kms:ap-south-1:1:key/k';
const US = { 'aws:RequestedRegion': 'us-east-1' };

test('what aws.sh does is allowed, each part of it', () => {
  for (const [action, resource, keys] of [
    ['freetier:GetAccountPlanState', '*', US], ['servicequotas:GetServiceQuota'], ['budgets:ViewBudget', 'arn:aws:budgets::1:budget/house-month', US],
    ['ec2:DescribeInstances'], ['ec2:DescribeAddresses'], ['ec2:DescribeInstanceAttribute'], ['ec2:DescribeInstanceTypeOfferings'], ['ec2:DescribeVpcs'], ['ec2:DescribeSecurityGroupRules'], ['ec2:DescribeVolumes'], ['ec2:DescribeImages'],
    ['ssm:GetParameter', 'arn:aws:ssm:ap-south-1::parameter/aws/service/canonical/ubuntu/server/24.04/stable/current/amd64/hvm/ebs-gp3/ami-id'],
    ['ec2:CreateSecurityGroup', `${E}security-group/*`, { 'aws:RequestTag/wolf-house': 'a1' }], ['ec2:CreateSecurityGroup', `${E}vpc/vpc-1`], ['ec2:AuthorizeSecurityGroupIngress', `${E}security-group/sg-1`, OURS],
    ['ec2:AllocateAddress', `${E}elastic-ip/*`, { 'aws:RequestTag/wolf-house': 'a1' }],
    ...['t3.micro', 't3.small', 'c7i-flex.large', 'm7i-flex.large'].map((kind) => ['ec2:RunInstances', `${E}instance/*`, { ...NEW, 'ec2:InstanceType': kind }]),
    ['ec2:RunInstances', `${E}volume/*`, DISK],
    // (whether AWS names the hardware and the disk's speed when the order does not is not known: both ways have to pass)
    ['ec2:RunInstances', `${E}instance/*`, { ...NEW, 'ec2:InstanceType': 't3.small', 'ec2:Tenancy': 'default' }], ['ec2:RunInstances', `${E}volume/*`, { ...DISK, 'ec2:VolumeIops': '3000', 'ec2:VolumeThroughput': '125' }],
    // (Canonical's pictures carry AWS's alias for makers it has checked; which of the two words AWS compares is not known)
    ['ec2:RunInstances', UBUNTU, { 'ec2:Owner': '099720109477' }], ['ec2:RunInstances', UBUNTU, { 'ec2:Owner': 'amazon' }],
    ['ec2:RunInstances', `${E}subnet/subnet-1`], ['ec2:RunInstances', `${E}network-interface/*`], ['ec2:RunInstances', `${E}security-group/sg-1`, OURS],
    ...['instance', 'volume', 'network-interface'].map((r) => ['ec2:CreateTags', `${E}${r}/x`, { 'ec2:CreateAction': 'RunInstances' }]),
    ['ec2:CreateTags', `${E}elastic-ip/x`, { 'ec2:CreateAction': 'AllocateAddress' }], ['ec2:CreateTags', `${E}security-group/x`, { 'ec2:CreateAction': 'CreateSecurityGroup' }],
    ...['elastic-ip', 'instance', 'network-interface'].map((r) => ['ec2:AssociateAddress', `${E}${r}/x`, OURS]),
    ...['StopInstances', 'RebootInstances', 'TerminateInstances', 'GetConsoleOutput'].map((a) => [`ec2:${a}`, `${E}instance/i`, OURS]),
    ['ec2:StartInstances', `${E}instance/i`, { ...OURS, 'ec2:InstanceType': 't3.small' }],
    ['ec2:ReleaseAddress', `${E}elastic-ip/x`, OURS], ['ec2:DeleteSecurityGroup', `${E}security-group/x`, OURS],
    // the lock of the encrypted disk, with AWS's own key, which AWS asks for in the name of the one who starts the machine
    ...['CreateGrant', 'Decrypt', 'DescribeKey', 'GenerateDataKeyWithoutPlaintext', 'ReEncryptFrom', 'ReEncryptTo'].map((a) => [`kms:${a}`, KEY, EC2]),
    ['cloudtrail:LookupEvents'], ['cloudwatch:GetMetricStatistics'],
  ]) assert.equal(may(action, resource, keys), 'yes', `${action} ${resource} ${JSON.stringify(keys)}`);
  assert.equal(may('sts:GetCallerIdentity'), 'no', 'AWS answers this one without any right, as long as no rule forbids it');
});

test('another machine, another disk, another place, a thing that is not ours: refused', () => {
  for (const [want, action, resource, keys] of [
    ['DENY', 'ec2:RunInstances', `${E}instance/*`, { ...NEW, 'ec2:InstanceType': 'p5.48xlarge' }], ['DENY', 'ec2:RunInstances', `${E}instance/*`, { ...NEW, 'ec2:InstanceType': 'c7i-flex.xlarge' }],
    ['no', 'ec2:RunInstances', `${E}instance/*`, { 'ec2:InstanceType': 't3.small', 'ec2:MetadataHttpTokens': 'required' }],
    ['no', 'ec2:RunInstances', `${E}instance/*`, { ...NEW, 'aws:RequestTag/wolf-house-hours': undefined, 'ec2:InstanceType': 't3.small' }], // (it does not say its clock)
    ['no', 'ec2:RunInstances', `${E}instance/*`, { ...NEW, 'ec2:InstanceType': 't3.small', 'ec2:MetadataHttpTokens': 'optional' }],
    ['no', 'ec2:RunInstances', `${E}volume/*`, { ...DISK, 'ec2:VolumeSize': '900' }], ['no', 'ec2:RunInstances', `${E}volume/*`, { ...DISK, 'ec2:VolumeType': 'io2' }],
    ['no', 'ec2:RunInstances', `${E}volume/*`, { ...DISK, 'ec2:Encrypted': 'false' }],
    ['no', 'ec2:RunInstances', `${E}volume/*`, { ...DISK, 'aws:RequestTag/wolf-house': undefined }], // (away would not see it, and it would go on costing)
    ['DENY', 'ec2:RunInstances', `${E}volume/*`, { ...DISK, 'ec2:VolumeIops': '3001' }], ['DENY', 'ec2:RunInstances', `${E}volume/*`, { ...DISK, 'ec2:VolumeThroughput': '126' }],
    ...['dedicated', 'host'].map((t) => ['DENY', 'ec2:RunInstances', `${E}instance/*`, { ...NEW, 'ec2:InstanceType': 't3.small', 'ec2:Tenancy': t }]),
    ['no', 'ec2:RunInstances', UBUNTU, { 'ec2:Owner': 'aws-marketplace' }], ['no', 'ec2:RunInstances', UBUNTU, { 'ec2:Owner': '123456789012' }], ['no', 'ec2:RunInstances', UBUNTU], ['no', 'ec2:RunInstances', `${E}security-group/sg-9`],
    ['DENY', 'ec2:DescribeInstances', '*', US], ['DENY', 'ec2:RunInstances', 'arn:aws:ec2:us-east-1:1:instance/*', { ...NEW, ...US, 'ec2:InstanceType': 't3.small' }],
    ...['TerminateInstances', 'StopInstances', 'RebootInstances'].map((a) => ['no', `ec2:${a}`, `${E}instance/i`]), ['no', 'ec2:ReleaseAddress', `${E}elastic-ip/x`],
    ['DENY', 'ec2:StartInstances', `${E}instance/i`, { ...OURS, 'ec2:InstanceType': 'm7i.4xlarge' }],
    ['no', 'ec2:CreateTags', `${E}instance/i`], ['no', 'ec2:CreateTags', `${E}instance/i`, OURS], // (it cannot make a thing its own)
    ['no', 'ec2:CreateVolume', `${E}volume/*`], ['no', 'ec2:CreateImage', `${E}instance/i`, OURS], ['no', 'ec2:CreateSnapshot', `${E}volume/v`, OURS], ['no', 'ec2:GetPasswordData', `${E}instance/i`, OURS],
    ['no', 'ec2:CreateVpc'], ['no', 'ec2:CreateDefaultVpc'], ['no', 'ec2:AssociateIamInstanceProfile', `${E}instance/i`, OURS], ['no', 'ec2:AllocateAddress', `${E}elastic-ip/*`],
    ['no', 'ssm:GetParameter', 'arn:aws:ssm:ap-south-1:1:parameter/own'],
  ]) assert.match(may(action, resource, keys), new RegExp(`^${want}`), `${action} ${resource} ${JSON.stringify(keys)}`);
});

test('a key is reached only through a machine, and no key is changed', () => {
  for (const [action, keys] of [['kms:Decrypt'], ['kms:CreateGrant'], ['kms:Decrypt', { 'kms:ViaService': 's3.ap-south-1.amazonaws.com' }], ['kms:DescribeKey', { 'kms:ViaService': 'ec2.us-east-1.amazonaws.com' }],
    ['kms:CreateKey', EC2], ['kms:ScheduleKeyDeletion', EC2], ['kms:PutKeyPolicy', EC2], ['kms:ListKeys']]) assert.match(may(action, KEY, keys), /^DENY/, action);
});

test('no way to more rights, to the bill, to another plan, to a login or to files', () => {
  for (const action of `iam:CreateAccessKey iam:CreateUser iam:AttachUserPolicy iam:PutUserPolicy iam:DeleteUserPermissionsBoundary iam:CreatePolicyVersion iam:DeactivateMFADevice iam:PassRole iam:GetRole
    iam:PutRolePolicy iam:AttachRolePolicy iam:DeleteRolePermissionsBoundary iam:PutRolePermissionsBoundary iam:UpdateAssumeRolePolicy iam:UpdateRole iam:SetDefaultPolicyVersion iam:CreateOpenIDConnectProvider iam:CreateServiceLinkedRole
    organizations:CreateOrganization account:CloseAccount account:PutContactInformation payments:CreatePaymentInstrument billing:PutContractInformation freetier:UpgradeAccountPlan aws-marketplace:Subscribe savingsplans:CreateSavingsPlan
    ec2:PurchaseReservedInstancesOffering ec2:PurchaseHostReservation ec2:AllocateHosts ec2:RequestSpotInstances ec2:RequestSpotFleet ec2:CreateFleet ec2:ModifyInstanceAttribute ec2:ModifyImageAttribute ec2:ModifySnapshotAttribute
    ec2:ModifyInstanceCreditSpecification ec2:ModifyInstanceMetadataDefaults ec2:DisableEbsEncryptionByDefault ec2:CreateNatGateway route53domains:RegisterDomain sts:AssumeRole sts:AssumeRoleWithWebIdentity sts:AssumeRoot sts:GetFederationToken
    signin:AuthorizeOAuth2Access signin:CreateOAuth2Token s3:PutObject s3:GetObject s3:ListAllMyBuckets s3:PutBucketPolicy s3:PutAccountPublicAccessBlock ssm:SendCommand ssm:StartSession ssm:PutParameter
    lambda:CreateFunction bedrock:InvokeModel lightsail:CreateInstances gamelift:CreateFleet servicequotas:RequestServiceQuotaIncrease ce:GetCostAndUsage budgets:ModifyBudget cloudtrail:StopLogging cloudtrail:DeleteTrail support:CreateCase`.split(/\s+/)) {
    assert.match(may(action, '*', OURS), /^DENY/, action);
  }
});

test('it fits where it goes, and says nothing private', () => {
  assert.equal(Version, '2012-10-17');
  assert.ok(JSON.stringify(JSON.parse(TEXT)).replace(/\s/g, '').length <= 6144 - 500, 'AWS takes 6,144 characters, and some room is left');
  assert.equal(new Set(Statement.map((s) => s.Sid)).size, Statement.length);
  assert.deepEqual([...TEXT.matchAll(/\d{12}/g)].map((m) => m[0]), ['099720109477'], 'no account but the maker of Ubuntu');
});
